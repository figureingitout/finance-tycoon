using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Tycoon.Charts;
using Tycoon.Service;

namespace Tycoon.Screens
{
    /// <summary>
    /// Choices that belong to the phone and not to a run: help, warnings, colors and play statistics. Nothing here is
    /// ever sent anywhere, not even with a note to the maker. Only the <see cref="ReportBook"/> hears what is counted, and a build
    /// for players sends nothing of that before the player said yes.
    /// It is kept as plain lines of text, and anything unreadable falls back to its default.
    /// </summary>
    public sealed class DeviceSettings
    {
        private const int LongestLine = 200;
        private const int MostLines = 2_000;

        private readonly SortedDictionary<string, long> _counts = new SortedDictionary<string, long>(StringComparer.Ordinal);
        private readonly SortedSet<string> _marks = new SortedSet<string>(StringComparer.Ordinal);
        private bool _tips = true, _steps = true, _lessons = true, _movement = true, _taps = true, _sounds = true, _sky = true, _notes, _reports = true;
        private bool? _agreed;
        private ColorChoice _colors;
        private string _widgetRun = "";
        private ChartTools _tools = ChartTools.Default;

        /// <summary>Which notifications the player wants, once they are on. Money in and out would come nearly every day, so it starts off.</summary>
        private readonly bool[] _tells = { true, true, true, false, true, true };

        /// <summary>True when there is something to write to the phone.</summary>
        public bool Changed { get; private set; }

        public bool Tips { get => _tips; set => Set(ref _tips, value); }
        public bool FirstSteps { get => _steps; set => Set(ref _steps, value); }

        /// <summary>Whether lessons are offered where they are useful. They can always be started from the list.</summary>
        public bool Lessons { get => _lessons; set => Set(ref _lessons, value); }

        /// <summary>Whether pages fade in and sheets slide up.</summary>
        public bool Movement { get => _movement; set => Set(ref _movement, value); }

        /// <summary>Whether the phone answers a tap with a very light knock.</summary>
        public bool Taps { get => _taps; set => Set(ref _taps, value); }

        /// <summary>Whether bells, orders, big moments and the city can be heard.</summary>
        public bool Sounds { get => _sounds; set => Set(ref _sounds, value); }

        /// <summary>Whether the maps of cities show the hour, the season and the weather.</summary>
        public bool LivingSky { get => _sky; set => Set(ref _sky, value); }

        /// <summary>Whether the phone may tell the player what happens while the app is closed. Off until the player turns it on.</summary>
        public bool Notes { get => _notes; set => Set(ref _notes, value); }

        /// <summary>Whether a test build sends its reports by itself. Builds for players ask first, see <see cref="Agreed"/>.</summary>
        public bool Reports { get => _reports; set => Set(ref _reports, value); }

        /// <summary>What the player said when asked if this phone may send reports. Null until they answer, and until then nothing is sent.</summary>
        public bool? Agreed { get => _agreed; set => Set(ref _agreed, value); }

        /// <summary>Hears of everything that is counted.</summary>
        internal Action<string, long>? Counted;

        /// <summary>What the large chart draws over the prices.</summary>
        public ChartTools Tools { get => _tools; set => Set(ref _tools, value); }

        /// <summary>The run on the phone's widget, or empty.</summary>
        public string WidgetRun
        {
            get => _widgetRun;
            set
            {
                Changed |= _widgetRun != value;
                _widgetRun = value;
            }
        }


        public bool Tells(NoteKind kind) => _tells[(int)kind];
        public void Tell(NoteKind kind, bool on) => Set(ref _tells[(int)kind], on);
        public ColorChoice Colors { get => _colors; set => Set(ref _colors, value); }

        private void Set<T>(ref T field, T value)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return;
            field = value;
            Changed = true;
        }

        // ---- Things seen, finished or turned off ------------------------------------------------------------

        public bool HasSeenTip(string id) => _marks.Contains("tip " + id);
        public void SeeTip(string id) => Mark("tip " + id);
        public bool IsStepDone(string id) => _marks.Contains("step " + id);
        public void FinishStep(string id) => Mark("step " + id);
        public bool IsLessonDone(string id) => _marks.Contains("lesson " + id);
        public void FinishLesson(string id) => Mark("lesson " + id);

        /// <summary>True for a lesson the player did not want now. It is not offered again.</summary>
        public bool IsLessonPutOff(string id) => _marks.Contains("no lesson " + id);
        public void PutOffLesson(string id) => Mark("no lesson " + id);
        public bool IsWarningOff(string id) => _marks.Contains("warning " + id);
        public void TurnWarningOff(string id) => Mark("warning " + id);

        /// <summary>True if this phone keeps track of the big moments of this run.</summary>
        public bool KnowsMoments(string run) => _marks.Contains(Moments + run);
        public void KnowMoments(string run) => Mark(Moments + run);

        /// <summary>True for a big moment whose scene was shown, or that lay behind the player before this phone kept track.</summary>
        public bool HasSeenMoment(string run, MomentKind kind) => _marks.Contains(Moments + run + " " + kind);
        public void SeeMoment(string run, MomentKind kind) => Mark(Moments + run + " " + kind);
        private const string Moments = "moments ";

        /// <summary>Brings back every tip, lesson, first step and warning.</summary>
        public void ResetHelp()
        {
            _marks.RemoveWhere(mark => !mark.StartsWith(Moments, StringComparison.Ordinal));
            _tips = _steps = _lessons = Changed = true;
        }

        private void Mark(string mark)
        {
            if (_marks.Add(mark)) Changed = true;
        }

        // ---- Play statistics --------------------------------------------------------------------------------

        public void Count(string what, long amount = 1)
        {
            _counts.TryGetValue(what, out long before);
            _counts[what] = before + amount;
            Changed = true;
            Counted?.Invoke(what, amount);
        }

        public long CountOf(string what) => _counts.TryGetValue(what, out long count) ? count : 0;

        public void ClearStatistics()
        {
            _counts.Clear();
            Changed = true;
        }

        /// <summary>The statistics as text the player can read before sharing. There are no names, amounts or dates in it.</summary>
        /// <param name="stays">True if none of it is ever sent by itself.</param>
        public string Statistics(bool stays = true)
        {
            var text = new StringBuilder("Bricks & Tickers play statistics\n" + (stays ? "Kept only on this device. Nothing is sent anywhere by itself.\n" : ""));
            foreach (string group in new[] { "time", "screen", "action", "help" })
            {
                bool any = false;
                foreach (KeyValuePair<string, long> item in _counts)
                {
                    if (!item.Key.StartsWith(group + " ", StringComparison.Ordinal)) continue;
                    if (!any) text.Append('\n').Append(group == "time" ? "Seconds played" : group == "screen" ? "Screens opened" : group == "action" ? "Things done" : "Help used").Append('\n');
                    any = true;
                    text.Append("  ").Append(item.Key.Substring(group.Length + 1)).Append(": ").Append(item.Value.ToString("N0", CultureInfo.InvariantCulture)).Append('\n');
                }
            }
            return text.ToString();
        }

        // ---- Keeping it -------------------------------------------------------------------------------------

        public static DeviceSettings Read(string text)
        {
            var settings = new DeviceSettings();
            string[] lines = text.Split('\n');
            for (int i = 0; i < lines.Length && i < MostLines; i++)
            {
                string line = lines[i].Trim();
                int at = line.IndexOf('=');
                if (at <= 0 || line.Length > LongestLine) continue;
                string key = line.Substring(0, at), value = line.Substring(at + 1);
                if (key == "mark") settings._marks.Add(value);
                else if (key.StartsWith("count ", StringComparison.Ordinal))
                {
                    if (long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long count)) settings._counts[key.Substring(6)] = Math.Min(count, long.MaxValue / 2);
                }
                else if (key == "colors")
                {
                    if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int choice) && Enum.IsDefined(typeof(ColorChoice), choice)) settings._colors = (ColorChoice)choice;
                }
                else if (key == "tips") settings._tips = value != "off";
                else if (key == "steps") settings._steps = value != "off";
                else if (key == "lessons") settings._lessons = value != "off";
                else if (key == "movement") settings._movement = value != "off";
                else if (key == "taps") settings._taps = value != "off";
                else if (key == "sounds") settings._sounds = value != "off";
                else if (key == "sky") settings._sky = value != "off";
                else if (key == "tools") settings._tools = ChartTools.Read(value);
                else if (key == "widget") settings._widgetRun = value;
                else if (key == "notes") settings._notes = value == "on";
                else if (key == "reports") settings._reports = value != "off";
                else if (key == "agreed") settings._agreed = value == "yes" ? true : value == "no" ? false : (bool?)null;
                else if (key.StartsWith("tell ", StringComparison.Ordinal))
                {
                    if (Enum.TryParse(key.Substring(5), out NoteKind kind) && Enum.IsDefined(typeof(NoteKind), kind)) settings._tells[(int)kind] = value == "on";
                }
            }
            return settings;
        }

        /// <summary>Everything as text to keep. Counts as saved from now on.</summary>
        public string Write()
        {
            var text = new StringBuilder();
            text.Append("tips=").Append(_tips ? "on" : "off").Append("\nsteps=").Append(_steps ? "on" : "off").Append("\nlessons=").Append(_lessons ? "on" : "off")
                .Append("\nmovement=").Append(_movement ? "on" : "off").Append("\ntaps=").Append(_taps ? "on" : "off").Append("\nsounds=").Append(_sounds ? "on" : "off").Append("\nsky=").Append(_sky ? "on" : "off")
                .Append("\ncolors=").Append(((int)_colors).ToString(CultureInfo.InvariantCulture)).Append('\n');
            text.Append("tools=").Append(_tools.Write()).Append('\n');
            text.Append("widget=").Append(_widgetRun).Append('\n').Append("notes=").Append(_notes ? "on" : "off").Append("\nreports=").Append(_reports ? "on" : "off").Append('\n');
            if (_agreed != null) text.Append("agreed=").Append(_agreed == true ? "yes" : "no").Append('\n');
            foreach (NoteKind kind in Enum.GetValues(typeof(NoteKind))) text.Append("tell ").Append(kind).Append('=').Append(_tells[(int)kind] ? "on" : "off").Append('\n');
            foreach (string mark in _marks) text.Append("mark=").Append(mark).Append('\n');
            foreach (KeyValuePair<string, long> item in _counts) text.Append("count ").Append(item.Key).Append('=').Append(item.Value.ToString(CultureInfo.InvariantCulture)).Append('\n');
            Changed = false;
            return text.ToString();
        }
    }
}
