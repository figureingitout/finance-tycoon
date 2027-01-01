using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Tycoon.Service;
using Tycoon.Sim.Core;

namespace Tycoon.Screens
{
    /// <summary>
    /// How one stretch of time went on this phone: how smoothly each page ran, what took long, memory, battery, faults, and
    /// what the player used. Only test builds keep one.
    /// </summary>
    public sealed class HealthLog
    {
        /// <summary>A frame that takes longer than this many milliseconds shows as a small jerk: one of sixty in a second was left out.</summary>
        public const double SlowFrame = 25;

        private const int MostTimes = 300, MostFaults = 30, LongestFault = 900, MostUses = 600, MostMoves = 20, MostFacts = 500, MostOdd = 60;
        internal const char NewLine = '\u2028';

        private sealed class Times
        {
            public long Count, Slow;
            public double Sum, Worst;
        }

        private sealed class Fault
        {
            public string Where = "", Text = "";
            public long Count;
        }

        private readonly SortedDictionary<string, Times> _times = new SortedDictionary<string, Times>(StringComparer.Ordinal);
        private readonly SortedDictionary<string, long> _marks = new SortedDictionary<string, long>(StringComparer.Ordinal);
        private readonly List<Fault> _faults = new List<Fault>();
        private readonly SortedDictionary<string, long> _uses = new SortedDictionary<string, long>(StringComparer.Ordinal);

        private readonly List<OwnMove> _moves = new List<OwnMove>(), _jumps = new List<OwnMove>();

        private sealed class Odd
        {
            public long Count, Size;
            public string Example = "";
        }

        private readonly SortedDictionary<string, long> _facts = new SortedDictionary<string, long>(StringComparer.Ordinal);
        private readonly SortedDictionary<string, Odd> _odd = new SortedDictionary<string, Odd>(StringComparer.Ordinal);

        /// <summary>The day it began, by the phone's calendar.</summary>
        public GameDate Since { get; private set; }

        public HealthLog(GameDate since) { Since = since; }

        /// <summary>Something that happens often and should be quick.</summary>
        /// <param name="slowFrom">From how many milliseconds it counts as slow.</param>
        public void Time(string what, double milliseconds, double slowFrom)
        {
            if (!(milliseconds >= 0)) return;
            if (!_times.TryGetValue(what, out Times times))
            {
                if (_times.Count >= MostTimes) return;
                _times[what] = times = new Times();
            }
            times.Count++;
            times.Sum += milliseconds;
            times.Worst = Math.Max(times.Worst, milliseconds);
            if (milliseconds >= slowFrom) times.Slow++;
        }

        /// <summary>The most there ever was of something, such as memory.</summary>
        public void Most(string what, long amount)
        {
            _marks.TryGetValue(what, out long before);
            if (amount > before) _marks[what] = amount;
        }

        public void Count(string what, long amount = 1)
        {
            _marks.TryGetValue(what, out long before);
            _marks[what] = before + amount;
        }

        /// <summary>Something went wrong. The same fault on the same page is kept once and counted.</summary>
        public void Broke(string page, string text)
        {
            text = text.Trim().Replace("\r", "");
            if (text.Length > LongestFault) text = text.Substring(0, LongestFault);
            Fault? known = _faults.Find(fault => fault.Where == page && fault.Text == text);
            if (known != null) known.Count++;
            else if (_faults.Count < MostFaults) _faults.Add(new Fault { Where = page, Text = text, Count = 1 });
            else Count("more faults");
        }

        /// <summary>An order of the player that moved a price a lot. The furthest are kept.</summary>
        public void Moved(OwnMove move)
        {
            Count("orders that moved a price 1% or more");
            Keep(_moves, move);
        }

        /// <summary>A day on which the net worth jumped. The furthest are kept.</summary>
        public void Jumped(OwnMove jump) => Keep(_jumps, jump);

        private static void Keep(List<OwnMove> list, OwnMove move)
        {
            int at = list.FindIndex(other => other.Size < move.Size);
            list.Insert(at < 0 ? list.Count : at, move);
            if (list.Count > MostMoves) list.RemoveAt(MostMoves);
        }

        /// <summary>One number about the run. Numbers with the same name are added up, or the most or the least is kept.</summary>
        public void Add(RunFact fact)
        {
            string key = fact.Group + "|" + (int)fact.Unit + (int)fact.Kind + fact.Name;
            if (!_facts.TryGetValue(key, out long before))
            {
                if (_facts.Count < MostFacts) _facts[key] = fact.Value;
                return;
            }
            _facts[key] = fact.Kind == FactKind.Most ? Math.Max(before, fact.Value) : fact.Kind == FactKind.Least ? Math.Min(before, fact.Value) : Sum(before, fact.Value);
        }

        /// <summary>Very large amounts stop at the largest number instead of turning around.</summary>
        private static long Sum(long a, long b) => b > 0 && a > long.MaxValue - b ? long.MaxValue : b < 0 && a < -long.MaxValue - b ? -long.MaxValue : a + b;

        /// <summary>Something that should not happen, or hardly ever.</summary>
        public void Add(OddThing thing) => AddOdd(thing.What, 1, thing.Size, thing.Example);

        private void AddOdd(string what, long count, long size, string example)
        {
            if (!_odd.TryGetValue(what, out Odd odd))
            {
                if (_odd.Count >= MostOdd) return;
                _odd[what] = odd = new Odd { Size = -1 };
            }
            odd.Count += count;
            if (size > odd.Size) (odd.Size, odd.Example) = (size, example);
        }

        /// <summary>What looks wrong and where the net worth jumped, which is what to look into first.</summary>
        internal void AddOddThings(StringBuilder text)
        {
            text.Append("\nLOOKS WRONG (times, the largest one)\n");
            if (_odd.Count == 0) text.Append("  nothing\n");
            foreach (KeyValuePair<string, Odd> odd in _odd) text.Append("  ").Append(Whole(odd.Value.Count)).Append("x ").Append(odd.Key).Append(". ").Append(odd.Value.Example).Append('\n');
            if (_jumps.Count == 0) return;
            text.Append("\nDAYS ON WHICH THE NET WORTH CHANGED BY 20% OR MORE, the furthest first\n");
            foreach (OwnMove jump in _jumps) text.Append("  ").Append(jump.Words).Append('\n');
        }

        /// <summary>Everything that was counted in the run, one line for each group.</summary>
        internal void AddFacts(StringBuilder text)
        {
            if (_facts.Count == 0) return;
            text.Append("\nWHAT HAPPENED IN THE RUN\n");
            string open = "";
            foreach (KeyValuePair<string, long> fact in _facts)
            {
                int at = fact.Key.IndexOf('|');
                string group = fact.Key.Substring(0, at);
                text.Append(group != open ? (open.Length > 0 ? "\n  " : "  ") + group + ": " : "; ");
                open = group;
                char unit = fact.Key[at + 1];
                string number = unit == '2' ? (fact.Value / 100m).ToString("0.0", CultureInfo.InvariantCulture) + "%" : (fact.Value < 0 ? "-" : "") + (unit == '1' ? "$" : "") + Math.Abs(fact.Value).ToString("N0", CultureInfo.InvariantCulture);
                text.Append(fact.Key, at + 3, fact.Key.Length - at - 3).Append(' ').Append(number);
            }
            text.Append('\n');
        }

        /// <summary>The player's own orders that moved prices the furthest, and nothing if there were none.</summary>
        internal void AddMoves(StringBuilder text)
        {
            if (_moves.Count == 0) return;
            text.Append("\nOWN ORDERS THAT MOVED A PRICE 1% OR MORE, the furthest first\n");
            foreach (OwnMove move in _moves) text.Append("  ").Append(move.Words).Append('\n');
        }

        /// <summary>Something the player opened or did.</summary>
        public void Use(string what, long amount)
        {
            if (!_uses.TryGetValue(what, out long before) && _uses.Count >= MostUses) return;
            _uses[what] = before + amount;
        }

        public long UseOf(string what) => _uses.TryGetValue(what, out long count) ? count : 0;

        /// <summary>Everything the player did of one group, the most first, without the name of the group.</summary>
        public List<KeyValuePair<string, long>> Uses(string group)
        {
            var found = new List<KeyValuePair<string, long>>();
            foreach (KeyValuePair<string, long> item in _uses)
            {
                if (item.Key.StartsWith(group + " ", StringComparison.Ordinal)) found.Add(new KeyValuePair<string, long>(item.Key.Substring(group.Length + 1), item.Value));
            }
            found.Sort((a, b) => b.Value != a.Value ? b.Value.CompareTo(a.Value) : string.CompareOrdinal(a.Key, b.Key));
            return found;
        }

        /// <summary>True if there is nothing to tell about, because nobody played.</summary>
        public bool IsEmpty => _uses.Count == 0 && _faults.Count == 0;

        // ---- The report -------------------------------------------------------------------------------------

        /// <summary>What is worth knowing, the worst first.</summary>
        public void AddTo(StringBuilder text)
        {
            // A very long report is cut off at the end, and faults are long.
            text.Append("\nTHE PHONE\n");
            foreach (KeyValuePair<string, long> mark in _marks) text.Append("  ").Append(mark.Key).Append(": ").Append(mark.Value.ToString("N0", CultureInfo.InvariantCulture)).Append('\n');

            text.Append("\nFAULTS\n");
            if (_faults.Count == 0) text.Append("  none\n");
            for (int i = 0; i < _faults.Count; i++)
            {
                // The same fault on several pages is told once.
                if (_faults.FindIndex(fault => fault.Text == _faults[i].Text) < i) continue;
                string between = "  ";
                foreach (Fault fault in _faults)
                {
                    if (fault.Text != _faults[i].Text) continue;
                    text.Append(between).Append(fault.Count).Append("x on ").Append(fault.Where);
                    between = ", ";
                }
                text.Append(": ").Append(_faults[i].Text.Replace("\n", "\n    ")).Append('\n');
            }

            AddTimes(text, "FRAMES, slow from " + SlowFrame.ToString("0", CultureInfo.InvariantCulture) + " ms", "frame ");
            AddTimes(text, "MAKING A PAGE", "page ");
            AddTimes(text, "THE REST", "");
        }

        private void AddTimes(StringBuilder text, string title, string group)
        {
            var found = new List<KeyValuePair<string, Times>>();
            foreach (KeyValuePair<string, Times> item in _times)
            {
                bool other = !item.Key.StartsWith("frame ", StringComparison.Ordinal) && !item.Key.StartsWith("page ", StringComparison.Ordinal);
                if (group.Length == 0 ? other : item.Key.StartsWith(group, StringComparison.Ordinal)) found.Add(item);
            }
            if (found.Count == 0) return;
            found.Sort((a, b) => b.Value.Slow != a.Value.Slow ? b.Value.Slow.CompareTo(a.Value.Slow) : string.CompareOrdinal(a.Key, b.Key));
            text.Append('\n').Append(title).Append(" (times, average ms, worst ms, slow)\n");
            foreach (KeyValuePair<string, Times> item in found)
            {
                Times times = item.Value;
                text.Append("  ").Append(item.Key.Substring(group.Length)).Append(": ").Append(Whole(times.Count)).Append(", ").Append((times.Sum / times.Count).ToString("0.0", CultureInfo.InvariantCulture))
                    .Append(", ").Append(times.Worst.ToString("0", CultureInfo.InvariantCulture)).Append(", ").Append(Whole(times.Slow)).Append('\n');
            }
        }

        private static string Whole(long number) => number.ToString(CultureInfo.InvariantCulture);

        // ---- Keeping it -------------------------------------------------------------------------------------

        internal void Write(StringBuilder text)
        {
            text.Append("since\t").Append(Whole(Since.DayNumber)).Append('\n');
            foreach (KeyValuePair<string, long> use in _uses) text.Append("use\t").Append(use.Key).Append('\t').Append(Whole(use.Value)).Append('\n');
            foreach (KeyValuePair<string, Times> item in _times)
            {
                text.Append("time\t").Append(item.Key).Append('\t').Append(Whole(item.Value.Count)).Append('\t').Append(Whole(item.Value.Slow)).Append('\t')
                    .Append(item.Value.Sum.ToString("R", CultureInfo.InvariantCulture)).Append('\t').Append(item.Value.Worst.ToString("R", CultureInfo.InvariantCulture)).Append('\n');
            }
            foreach (KeyValuePair<string, long> mark in _marks) text.Append("mark\t").Append(mark.Key).Append('\t').Append(Whole(mark.Value)).Append('\n');
            foreach (OwnMove move in _moves) text.Append("move\t").Append(Whole(move.Size)).Append('\t').Append(move.Words).Append('\n');
            foreach (OwnMove jump in _jumps) text.Append("jump\t").Append(Whole(jump.Size)).Append('\t').Append(jump.Words).Append('\n');
            foreach (KeyValuePair<string, long> fact in _facts) text.Append("fact\t").Append(fact.Key).Append('\t').Append(Whole(fact.Value)).Append('\n');
            foreach (KeyValuePair<string, Odd> odd in _odd) text.Append("odd\t").Append(odd.Key).Append('\t').Append(Whole(odd.Value.Count)).Append('\t').Append(Whole(odd.Value.Size)).Append('\t').Append(odd.Value.Example.Replace('\t', ' ').Replace('\n', ' ')).Append('\n');
            foreach (Fault fault in _faults) text.Append("fault\t").Append(fault.Where).Append('\t').Append(Whole(fault.Count)).Append('\t').Append(fault.Text.Replace('\t', ' ').Replace('\n', NewLine)).Append('\n');
        }

        /// <summary>One line of what was kept. Whatever cannot be read is left out.</summary>
        internal void Read(string line)
        {
            string[] parts = line.Split('\t');
            if (parts.Length == 2 && parts[0] == "since" && Number(parts[1], out long day) && day < int.MaxValue) Since = GameDate.FromDayNumber(day);
            else if (parts.Length == 6 && parts[0] == "time" && Number(parts[2], out long count) && count > 0 && Number(parts[3], out long slow)
                && double.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out double sum) && double.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out double worst) && _times.Count < MostTimes)
                _times[parts[1]] = new Times { Count = count, Slow = slow, Sum = sum, Worst = worst };
            else if (parts.Length == 3 && parts[0] == "mark" && Number(parts[2], out long amount)) _marks[parts[1]] = amount;
            else if (parts.Length == 3 && parts[0] == "use" && Number(parts[2], out long uses)) Use(parts[1], uses);
            else if (parts.Length == 3 && parts[0] == "move" && Number(parts[1], out long size) && size <= int.MaxValue) Keep(_moves, new OwnMove((int)size, parts[2]));
            else if (parts.Length == 3 && parts[0] == "jump" && Number(parts[1], out long far) && far <= int.MaxValue) Keep(_jumps, new OwnMove((int)far, parts[2]));
            else if (parts.Length == 3 && parts[0] == "fact" && IsFact(parts[1]) && long.TryParse(parts[2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long value) && _facts.Count < MostFacts) _facts[parts[1]] = value;
            else if (parts.Length == 5 && parts[0] == "odd" && Number(parts[2], out long often) && Number(parts[3], out long largest)) AddOdd(parts[1], often, largest, parts[4]);
            else if (parts.Length == 4 && parts[0] == "fault" && Number(parts[2], out long times) && _faults.Count < MostFaults)
                _faults.Add(new Fault { Where = parts[1], Count = times, Text = parts[3].Replace(NewLine, '\n') });
        }

        private static bool IsFact(string key)
        {
            int at = key.IndexOf('|');
            return at > 0 && key.Length > at + 3 && key[at + 1] >= '0' && key[at + 1] <= '2' && key[at + 2] >= '0' && key[at + 2] <= '2';
        }

        private static bool Number(string text, out long number) => long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number);
    }
}
