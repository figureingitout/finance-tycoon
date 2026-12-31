using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Tycoon.Service;
using Tycoon.Sim.Core;

namespace Tycoon.Screens
{
    /// <summary>
    /// The reports that a test build sends to the maker of the game by itself: one about each day, each week and each
    /// month in which somebody played. They go out the next time the app is open. There is no name in them, and nothing
    /// is asked. Builds for players have no such book.
    /// </summary>
    public sealed class ReportBook
    {
        /// <summary>So that reports which cannot be sent never crowd out the player's own notes.</summary>
        public const int MostWaiting = 10;

        private const int MostRefused = 40;
        private static readonly string[] Names = { "DAILY", "WEEKLY", "MONTHLY" };

        private readonly Func<GameDate> _today;
        private readonly string _version;
        private readonly HealthLog[] _logs = new HealthLog[Names.Length];
        private string _run = "", _page = "", _frame = "";
        private Money _best;

        /// <param name="today">The day by the phone's calendar.</param>
        public ReportBook(Func<GameDate> today, string version)
        {
            _today = today;
            _version = version;
            for (int i = 0; i < _logs.Length; i++) _logs[i] = new HealthLog(today());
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
        }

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
        /// <returns>True if a stretch of time was over.</returns>
        public bool Update(FeedbackBox box, bool send)
        {
            GameDate today = _today();
            bool changed = false;
            for (int i = 0; i < _logs.Length; i++)
            {
                HealthLog log = _logs[i];

                // A clock that was set back must not hold the reports up for long.
                if (today >= log.Since.AddDays(-1) && (today <= log.Since || Stretch(i, today) == Stretch(i, log.Since))) continue;
                if (send && !box.IsClosed && !log.IsEmpty)
                {
                    DropOldest(box);
                    box.Add(FeedbackKind.Report, Make(i, today.AddDays(-1)), "", out _);
                }
                _logs[i] = new HealthLog(today);
                changed = true;
            }
            return changed;
        }

        private static long Stretch(int kind, GameDate day) => kind == 0 ? day.DayNumber : kind == 1 ? day.DayNumber - day.Weekday : day.Year * 12L + day.Month;

        private static void DropOldest(FeedbackBox box)
        {
            var waiting = new List<string>();
            foreach (FeedbackNote note in box.Waiting) if (note.Kind == FeedbackKind.Report) waiting.Add(note.Id);
            for (int i = 0; i <= waiting.Count - MostWaiting; i++) box.Delete(waiting[i]);
        }

        /// <summary>This week until now, for a player who wants to send a report at once.</summary>
        internal string SoFar(LocalGameService? game)
        {
            Watch(game);
            if (game != null) (_run, _best) = (game.GetRunReport(), game.BestWorth);
            return Make(1, _today());
        }

        /// <summary>What matters most comes first, because a very long report is cut off at the end.</summary>
        private string Make(int kind, GameDate last)
        {
            HealthLog log = _logs[kind];
            var text = new StringBuilder(Names[kind]).Append(" REPORT, ").Append(log.Since.Words);
            if (last > log.Since) text.Append(" to ").Append(last.Words);
            text.Append("\nVersion ").Append(_version).Append('\n');
            log.AddOddThings(text);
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
            foreach (HealthLog log in _logs) log.Write(text);
            return text.ToString();
        }

        /// <summary>What was kept. Anything unreadable is left out.</summary>
        public static ReportBook Read(string text, Func<GameDate> today, string version)
        {
            var book = new ReportBook(today, version);
            int at = -1;
            foreach (string line in text.Split('\n'))
            {
                if (line.StartsWith("since\t", StringComparison.Ordinal)) at++;
                if (at >= book._logs.Length) break;
                if (at >= 0) book._logs[at].Read(line);
                else if (line == "open\tyes") book.IsOpen = true;
                else if (line.StartsWith("run\t", StringComparison.Ordinal)) book._run = line.Substring(4).Replace(HealthLog.NewLine, '\n');
                else if (line.StartsWith("best\t", StringComparison.Ordinal) && long.TryParse(line.Substring(5), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long cents)) book._best = Money.FromCents(cents);
            }
            return book;
        }
    }
}
