using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Tycoon.Service;
using Tycoon.Sim.Core;

namespace Tycoon.Screens
{
    /// <summary>
    /// The reports that go to the maker of the game. A test build sends them by itself: one about each day, each week and
    /// each month in which somebody played. They go out the next time the app is open. One goes out at once when something
    /// new breaks, and one when the maker asked for it. A build for players sends nothing before the player said yes, and
    /// then only one a week and at most one a day about something that broke. There is no name in any of them.
    /// </summary>
    public sealed class ReportBook
    {
        /// <summary>So that reports which cannot be sent never crowd out the player's own notes.</summary>
        public const int MostWaiting = 10;

        /// <summary>Reports in one day about something that broke.</summary>
        public const int MostAboutFaults = 3;

        /// <summary>The same two for a build for players, because there are many of them.</summary>
        public const int MostWaitingForPlayers = 2, MostAboutFaultsForPlayers = 1;

        /// <summary>So that everything that breaks together is in one report.</summary>
        public const double SecondsAfterFault = 20;

        /// <summary>How long a request waits for a run to be opened, so that the report is about the run as it is now.</summary>
        public const double SecondsForRun = 120;

        private const int Weekly = 1;
        private const int MostRefused = 40, MostKinds = 100, LongestKind = 160;
        private static readonly string[] Names = { "DAILY", "WEEKLY", "MONTHLY" };

        private readonly Func<GameDate> _today;
        private readonly string _version;
        private readonly HealthLog[] _logs = new HealthLog[Names.Length];
        private string _run = "", _page = "", _frame = "";
        private Money _best;
        private readonly List<string> _told = new List<string>();
        private GameDate _toldOn;
        private int _toldTimes;
        private bool _faultWaits;
        private double _faultAt = -1, _askedAt = -1;
        private long _request, _answered;

        /// <param name="today">The day by the phone's calendar.</param>
        public ReportBook(Func<GameDate> today, string version)
        {
            _today = today;
            _version = version;
            _toldOn = today();
            for (int i = 0; i < _logs.Length; i++) _logs[i] = new HealthLog(today());
        }

        /// <summary>True in a build for players. Nothing may leave such a phone before the player said yes.</summary>
        public bool ForPlayers { get; set; }

        /// <summary>Whether reports may be sent from this phone.</summary>
        public bool MaySend(DeviceSettings settings) => ForPlayers ? settings.Agreed == true : settings.Reports;

        /// <summary>
        /// The player says whether reports may be sent. What was noticed before a yes is forgotten, and after a no the
        /// reports that still wait are deleted.
        /// </summary>
        public void Answer(DeviceSettings settings, bool yes, FeedbackBox? box)
        {
            if (ForPlayers) settings.Agreed = yes;
            else settings.Reports = yes;
            if (!yes && box != null) foreach (FeedbackNote note in new List<FeedbackNote>(box.Waiting)) if (note.Kind == FeedbackKind.Report) box.Delete(note.Id);
            if (!ForPlayers || !yes) return;
            for (int i = 0; i < _logs.Length; i++) _logs[i] = new HealthLog(_today());
            _told.Clear();
            (_faultWaits, _faultAt) = (false, -1);
        }

        /// <summary>True from the moment the app opens until it is left. Still true at the next start if the app crashed.</summary>
        public bool IsOpen { get; private set; }

        // ---- What happens -----------------------------------------------------------------------------------

        public void Time(string what, double milliseconds, double slowFrom)
        {
            foreach (HealthLog log in _logs) log.Time(what, milliseconds, slowFrom);
        }

        public void Frame(string page, double milliseconds)
        {
            if (page != _page) (_page, _frame) = (page, "frame " + page);
            Time(_frame, milliseconds, HealthLog.SlowFrame);
        }

        public void Most(string what, long amount)
        {
            foreach (HealthLog log in _logs) log.Most(what, amount);
        }

        public void Count(string what, long amount = 1)
        {
            foreach (HealthLog log in _logs) log.Count(what, amount);
        }

        public void Broke(string page, string text)
        {
            foreach (HealthLog log in _logs) log.Broke(page, text);
            if (_told.Count >= MostKinds || _told.Contains(KindOf(text))) return;
            _told.Add(KindOf(text));
            _faultWaits = true;
        }

        /// <summary>The first line without its numbers, so that the same fault with other amounts is not told again.</summary>
        private static string KindOf(string text)
        {
            var kind = new StringBuilder();
            foreach (char letter in text.Trim())
            {
                if (letter == '\n' || letter == '\r' || letter == '\t' || kind.Length == LongestKind) break;
                if (letter < '0' || letter > '9') kind.Append(letter);
            }
            return kind.ToString();
        }

        /// <summary>The maker of the game asked for a report. Each request has a higher number than the one before.</summary>
        public void Asked(long request) => _request = Math.Max(_request, request);

        internal void Use(string what, long amount = 1)
        {
            foreach (HealthLog log in _logs) log.Use(what, amount);
        }

        /// <summary>Takes down what the run noticed since the last time. Call often.</summary>
        internal void Watch(LocalGameService? game)
        {
            if (game == null) return;
            foreach (OwnMove move in game.Moves.Take())
            {
                foreach (HealthLog log in _logs) log.Moved(move);
            }
            if (game.Watcher.IsEmpty) return;
            game.Watcher.Take(
                fact => { foreach (HealthLog log in _logs) log.Add(fact); },
                odd => { foreach (HealthLog log in _logs) log.Add(odd); },
                jump => { foreach (HealthLog log in _logs) log.Jumped(jump); });
        }

        /// <summary>The app came to the front.</summary>
        public void Opened()
        {
            if (IsOpen) Count("closed by a crash or by the phone");
            IsOpen = true;
            Count("opened with version " + _version);
        }

        /// <summary>The app is left. How the run stands now goes into the next reports.</summary>
        internal void Left(LocalGameService? game)
        {
            IsOpen = false;
            if (game == null) return;
            Watch(game);
            _run = game.GetRunReport();
            _best = game.BestWorth;
        }

        // ---- The reports ------------------------------------------------------------------------------------

        /// <summary>Puts a report in the box about each stretch of time that is over. Call often.</summary>
        /// <param name="send">False if the player turned the reports off. Then what was noticed is thrown away.</param>
        /// <param name="seconds">A clock that only goes forward while the app is open.</param>
        /// <returns>True if something changed that should be kept.</returns>
        public bool Update(FeedbackBox box, bool send, LocalGameService? game = null, double seconds = 0)
        {
            GameDate today = _today();
            bool changed = SendAtOnce(box, send, game, seconds, today);
            for (int i = 0; i < _logs.Length; i++)
            {
                HealthLog log = _logs[i];

                // A clock that was set back must not hold the reports up for long.
                if (today >= log.Since.AddDays(-1) && (today <= log.Since || Stretch(i, today) == Stretch(i, log.Since))) continue;
                if (send && !box.IsClosed && !log.IsEmpty && (!ForPlayers || i == Weekly))
                {
                    DropOldest(box);
                    box.Add(FeedbackKind.Report, Make(i, today.AddDays(-1)), "", out _);
                }
                _logs[i] = new HealthLog(today);
                changed = true;
            }
            return changed;
        }

        private bool SendAtOnce(FeedbackBox box, bool send, LocalGameService? game, double seconds, GameDate today)
        {
            if (_toldOn != today)
            {
                _toldOn = today;
                _toldTimes = 0;
                _told.Clear();
            }
            bool asked = _request > _answered && !ForPlayers, broke = false;
            if (asked && game == null)
            {
                // Without a run there are only its old numbers to tell. Most of the time one opens soon.
                if (_askedAt < 0 || _askedAt > seconds) _askedAt = seconds;
                asked = seconds >= _askedAt + SecondsForRun;
            }
            if (_faultWaits)
            {
                if (_faultAt < 0 || _faultAt > seconds + SecondsAfterFault) _faultAt = seconds + SecondsAfterFault;
                broke = seconds >= _faultAt;
            }
            if (!asked && !broke) return false;
            if (broke) (_faultWaits, _faultAt) = (false, -1);
            bool faults = broke && _toldTimes < (ForPlayers ? MostAboutFaultsForPlayers : MostAboutFaults);
            if (faults) _toldTimes++;
            if (send && !box.IsClosed && (asked || faults))
            {
                LookAt(game);
                DropOldest(box);
                box.Add(FeedbackKind.Report, Make(asked ? Weekly : 0, today, asked ? "REPORT ON REQUEST " + _request.ToString(CultureInfo.InvariantCulture) + ", this week" : "REPORT ABOUT A FAULT", game != null), "", out _);
            }
            if (asked) (_answered, _askedAt) = (_request, -1);
            return true;
        }

        private static long Stretch(int kind, GameDate day) => kind == 0 ? day.DayNumber : kind == 1 ? day.DayNumber - day.Weekday : day.Year * 12L + day.Month;

        private void DropOldest(FeedbackBox box)
        {
            var waiting = new List<string>();
            foreach (FeedbackNote note in box.Waiting) if (note.Kind == FeedbackKind.Report) waiting.Add(note.Id);
            for (int i = 0; i <= waiting.Count - (ForPlayers ? MostWaitingForPlayers : MostWaiting); i++) box.Delete(waiting[i]);
        }

        /// <summary>This week until now, for a player who wants to send a report at once.</summary>
        internal string SoFar(LocalGameService? game)
        {
            LookAt(game);
            return Make(Weekly, _today());
        }

        private void LookAt(LocalGameService? game)
        {
            if (game == null) return;
            try
            {
                Watch(game);
                (_run, _best) = (game.GetRunReport(), game.BestWorth);
            }
            catch (Exception error) when (error is InvalidOperationException || error is ArgumentException || error is ArithmeticException || error is NullReferenceException)
            {
                // A game that broke may not be able to tell about itself. The rest of the report matters all the more.
                _run = "THE RUN\n  could not be read: " + error.Message + "\n";
            }
        }

        /// <summary>What matters most comes first, because a very long report is cut off at the end.</summary>
        private string Make(int kind, GameDate last, string title = "", bool isOpen = true)
        {
            HealthLog log = _logs[kind];
            var text = new StringBuilder(title.Length > 0 ? title : Names[kind] + " REPORT").Append(", ").Append(log.Since.Words);
            if (last > log.Since) text.Append(" to ").Append(last.Words);
            text.Append("\nVersion ").Append(_version).Append('\n');
            log.AddOddThings(text);
            if (!isOpen) text.Append("No run is open. Its numbers are from when one was last open.\n");
            text.Append(_run);
            log.AddMoves(text);
            log.AddFacts(text);
            UsageLog.AddTo(text, log, _best, MostRefused);
            log.AddTo(text);
            text.Append("\nEVERYTHING COUNTED\n");
            foreach (string group in new[] { "time", "screen", "action", "help", "mode" })
            {
                List<KeyValuePair<string, long>> uses = log.Uses(group);
                if (uses.Count == 0) continue;
                text.Append("  ").Append(group).Append(": ");
                for (int i = 0; i < uses.Count; i++) text.Append(i > 0 ? ", " : "").Append(uses[i].Key).Append(' ').Append(uses[i].Value.ToString(CultureInfo.InvariantCulture));
                text.Append('\n');
            }
            return text.ToString();
        }

        // ---- Keeping it -------------------------------------------------------------------------------------

        public string Write()
        {
            var text = new StringBuilder("open\t").Append(IsOpen ? "yes" : "no").Append("\nbest\t").Append(_best.Cents.ToString(CultureInfo.InvariantCulture))
                .Append("\nrun\t").Append(_run.Replace('\n', HealthLog.NewLine)).Append('\n');
            text.Append("answered\t").Append(_answered.ToString(CultureInfo.InvariantCulture)).Append("\ntold\t").Append(_toldOn.DayNumber.ToString(CultureInfo.InvariantCulture))
                .Append('\t').Append(_toldTimes.ToString(CultureInfo.InvariantCulture)).Append('\t').Append(_faultWaits ? "waits" : "sent").Append('\n');
            foreach (string kind in _told) text.Append("kind\t").Append(kind).Append('\n');
            foreach (HealthLog log in _logs) log.Write(text);
            return text.ToString();
        }

        /// <summary>What was kept. Anything unreadable is left out.</summary>
        public static ReportBook Read(string text, Func<GameDate> today, string version)
        {
            var book = new ReportBook(today, version);
            int at = -1;
            bool sameDay = false;
            foreach (string line in text.Split('\n'))
            {
                if (line.StartsWith("since\t", StringComparison.Ordinal)) at++;
                if (at >= book._logs.Length) break;
                if (at >= 0) book._logs[at].Read(line);
                else if (line == "open\tyes") book.IsOpen = true;
                else if (line.StartsWith("run\t", StringComparison.Ordinal)) book._run = line.Substring(4).Replace(HealthLog.NewLine, '\n');
                else if (line.StartsWith("best\t", StringComparison.Ordinal) && long.TryParse(line.Substring(5), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long cents)) book._best = Money.FromCents(cents);
                else if (line.StartsWith("answered\t", StringComparison.Ordinal) && long.TryParse(line.Substring(9), NumberStyles.None, CultureInfo.InvariantCulture, out long answered)) book._request = book._answered = answered;
                else if (sameDay && line.StartsWith("kind\t", StringComparison.Ordinal) && book._told.Count < MostKinds) book._told.Add(line.Substring(5));
                else if (line.StartsWith("told\t", StringComparison.Ordinal)) sameDay = book.ReadTold(line.Split('\t'));
            }
            return book;
        }

        private bool ReadTold(string[] parts)
        {
            if (parts.Length != 4 || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out long day) || day != _toldOn.DayNumber || !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int times)) return false;
            _toldTimes = times;
            _faultWaits = parts[3] == "waits";
            return true;
        }
    }
}
