using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>What the best runs are compared by.</summary>
    public enum RecordKind
    {
        /// <summary>The result of finished runs with a goal, and the highest net worth of runs without one.</summary>
        Result = 0,
        BestYear = 1,
        Profit = 2,
        Property = 3,
        Bank = 4,
    }

    /// <summary>What one run has reached so far.</summary>
    public sealed class RunResult
    {
        public string RunId = "";
        public string Player = "";
        public GameMode Mode;
        public int Years;
        public Money Target;
        public int HoldDays;

        /// <summary>For challenges: its ID and name, and the medal if it was won.</summary>
        public string Challenge = "";
        public string ChallengeName = "";
        public Medal Medal;

        /// <summary>Below zero if it was not changed.</summary>
        public Money StartingCash;
        public Difficulty Difficulty;
        public bool Surprises;

        /// <summary>False if recessions, booms and the like were turned off.</summary>
        public bool WorldEvents = true;
        public ulong Seed;
        public long SavedAt;
        public GameDate Today;
        public Money Worth, BestWorth, BestProfit, BestProperty;
        public Fix BestYear, BestBank;
        public bool IsDone;
        public GameDate DoneOn;
        public Money DoneWorth;
        public long DonePlace;
        public long DaysToGoal;

        /// <summary>False if the game's owner changed something in it by hand.</summary>
        public bool IsFair = true;

        /// <summary>True if people grow old in it. Such runs are compared only with each other.</summary>
        public bool Aging;

        /// <summary>True if the last of the family died before the goal or the end.</summary>
        public bool EndedEarly;

        /// <summary>How many generations have played it.</summary>
        public int Generation = 1;
        internal List<EarnedAchievement> Earned { get; } = new List<EarnedAchievement>();

        /// <summary>Runs are only compared with runs that were started for the same thing.</summary>
        public string Group => Mode == GameMode.Challenge ? ChallengeName : GoalReader.Short(Mode, Years, Target, HoldDays);

        public long Score(RecordKind kind)
        {
            switch (kind)
            {
                case RecordKind.BestYear: return BestYear.Raw;
                case RecordKind.Profit: return BestProfit.Cents;
                case RecordKind.Property: return BestProperty.Cents;
                case RecordKind.Bank: return BestBank.Raw;
                default: return Mode == GameMode.Sandbox ? BestWorth.Cents : Mode == GameMode.TimeBased ? DoneWorth.Cents : -DaysToGoal;
            }
        }

        internal bool Counts(RecordKind kind) => kind == RecordKind.Result ? Mode == GameMode.Sandbox || (Mode == GameMode.Challenge ? Medal != Medal.None : IsDone && !(EndedEarly && Mode == GameMode.WealthTarget)) : Score(kind) > 0;
    }

    /// <summary>One achievement, and who earned it first on this phone.</summary>
    public readonly struct FirstEarned
    {
        public readonly string Id;
        public readonly string Player;
        public readonly GameDate On;

        public FirstEarned(string id, string player, GameDate on)
        {
            Id = id;
            Player = player;
            On = on;
        }
    }

    /// <summary>
    /// The best runs on this phone, apart from the saves, so that deleting a run keeps its place. A damaged file only
    /// loses these tables, never a game.
    /// </summary>
    public sealed class RecordBook
    {
        /// <summary>The weakest unfinished runs make room beyond this.</summary>
        private const int RunsKept = 300;
        private const int Layout = 1;

        private readonly string _path;
        private readonly ISaveDisk _disk;
        private readonly List<RunResult> _runs = new List<RunResult>();
        private readonly Dictionary<GameMode, List<FirstEarned>> _earned = new Dictionary<GameMode, List<FirstEarned>>();
        private bool _loaded;

        /// <summary>True if there is something the file does not have yet.</summary>
        private bool _changed;

        public RecordBook(string path, ISaveDisk disk)
        {
            _path = path;
            _disk = disk;
        }

        /// <summary>Best first, at most this many, only from runs in which people grow old or only from the others. Two copies of one run with the same score count once.</summary>
        public List<RunResult> Best(GameMode mode, RecordKind kind, string group, int most, bool aging = false)
        {
            Load();
            var found = _runs.FindAll(run => run.Mode == mode && run.Aging == aging && run.Counts(kind) && (kind != RecordKind.Result || run.Group == group));
            found.Sort((a, b) => a.Score(kind) != b.Score(kind) ? b.Score(kind).CompareTo(a.Score(kind)) : a.SavedAt != b.SavedAt ? a.SavedAt.CompareTo(b.SavedAt) : string.CompareOrdinal(a.RunId, b.RunId));
            for (int i = found.Count - 1; i > 0; i--)
            {
                if (found.FindIndex(run => run.Seed == found[i].Seed && run.Score(kind) == found[i].Score(kind)) < i) found.RemoveAt(i);
            }
            if (found.Count > most) found.RemoveRange(most, found.Count - most);
            return found;
        }

        /// <summary>Everything finished runs of this kind were started for, such as "10 years" and "30 years".</summary>
        public List<string> Groups(GameMode mode, bool aging = false)
        {
            Load();
            var found = new List<RunResult>();
            foreach (RunResult run in _runs)
                if (run.Mode == mode && run.Aging == aging && run.Counts(RecordKind.Result) && !found.Exists(other => other.Group == run.Group)) found.Add(run);
            found.Sort((a, b) => a.Years != b.Years ? a.Years.CompareTo(b.Years) : a.Target != b.Target ? (a.Target > Money.Zero ? a.Target.Cents : long.MaxValue).CompareTo(b.Target > Money.Zero ? b.Target.Cents : long.MaxValue) : a.HoldDays.CompareTo(b.HoldDays));
            return found.ConvertAll(run => run.Group);
        }

        /// <summary>The best medal this phone has for a challenge.</summary>
        public Medal BestMedal(string challenge)
        {
            Load();
            Medal best = Medal.None;
            foreach (RunResult run in _runs) if (run.Mode == GameMode.Challenge && run.Challenge == challenge && run.Medal > best) best = run.Medal;
            return best;
        }

        /// <summary>True if there is a result to compare with.</summary>
        public bool HasAny
        {
            get
            {
                Load();
                return _runs.Exists(run => run.Counts(RecordKind.Result));
            }
        }

        /// <summary>Everything ever earned in this kind of run on this phone.</summary>
        public IReadOnlyList<FirstEarned> Earned(GameMode mode)
        {
            Load();
            return _earned.TryGetValue(mode, out List<FirstEarned>? list) ? list : new List<FirstEarned>();
        }

        /// <summary>Where a run stands among those started for the same thing, starting at 1, or 0 if it is not in the table.</summary>
        public int PlaceOf(string runId, GameMode mode, string group, bool aging = false) => Best(mode, RecordKind.Result, group, int.MaxValue, aging).FindIndex(run => run.RunId == runId) + 1;

        /// <summary>Notes how far a run is. Runs the game's owner changed are left out.</summary>
        internal void Note(RunResult run)
        {
            Load();
            _runs.RemoveAll(other => other.RunId == run.RunId);
            _changed = true;
            if (!run.IsFair) return;
            _runs.Add(run);
            if (!_earned.TryGetValue(run.Mode, out List<FirstEarned>? list)) _earned[run.Mode] = list = new List<FirstEarned>();
            foreach (EarnedAchievement item in run.Earned)
                if (!list.Exists(other => other.Id == item.Id)) list.Add(new FirstEarned(item.Id, run.Player, item.On));
            while (_runs.Count > RunsKept)
            {
                RunResult weakest = _runs[0];
                foreach (RunResult other in _runs)
                    if (other.RunId != run.RunId && (weakest.RunId == run.RunId || (other.IsDone == weakest.IsDone ? other.BestWorth < weakest.BestWorth : weakest.IsDone))) weakest = other;
                _runs.Remove(weakest);
            }
        }

        /// <summary>Writes a new file next to the old one and swaps them, so that a crash leaves one of the two.</summary>
        public void Save()
        {
            if (!_changed) return;
            byte[] bytes = Encoding.UTF8.GetBytes(ToJson().ToString(Formatting.None));
            _disk.Write(_path + ".new", bytes);
            _disk.Move(_path + ".new", _path);
            _changed = false;
        }

        private void Load()
        {
            if (_loaded) return;
            _loaded = true;
            foreach (string place in new[] { _path, _path + ".new" })
            {
                try
                {
                    byte[]? bytes = _disk.Read(place);
                    if (bytes == null) continue;
                    FromJson(JObject.Parse(Encoding.UTF8.GetString(bytes)));
                    return;
                }
                catch (Exception error) when (error is JsonException || error is IOException || error is UnauthorizedAccessException || error is InvalidDataException || error is ArgumentException || error is FormatException || error is InvalidCastException || error is OverflowException)
                {
                    _runs.Clear();
                    _earned.Clear();
                }
            }
        }

        private JObject ToJson()
        {
            var runs = new JArray();
            foreach (RunResult run in _runs)
            {
                runs.Add(new JObject
                {
                    ["run"] = run.RunId, ["player"] = run.Player, ["mode"] = (int)run.Mode, ["years"] = run.Years, ["target"] = run.Target.Cents, ["hold_days"] = run.HoldDays, ["starting_cash"] = run.StartingCash.Cents,
                    ["difficulty"] = (int)run.Difficulty, ["surprises"] = run.Surprises, ["world_events"] = run.WorldEvents, ["seed"] = CommandLog.Hex(run.Seed), ["saved_at"] = run.SavedAt, ["today"] = run.Today.DayNumber, ["worth"] = run.Worth.Cents, ["best_worth"] = run.BestWorth.Cents,
                    ["best_profit"] = run.BestProfit.Cents, ["best_property"] = run.BestProperty.Cents, ["best_year"] = run.BestYear.Raw, ["best_bank"] = run.BestBank.Raw, ["done"] = run.IsDone, ["done_on"] = run.DoneOn.DayNumber,
                    ["done_worth"] = run.DoneWorth.Cents, ["done_place"] = run.DonePlace, ["days_to_goal"] = run.DaysToGoal, ["aging"] = run.Aging, ["ended_early"] = run.EndedEarly, ["generation"] = run.Generation,
                    ["challenge"] = run.Challenge, ["challenge_name"] = run.ChallengeName, ["medal"] = (int)run.Medal,
                });
            }
            var earned = new JObject();
            foreach (KeyValuePair<GameMode, List<FirstEarned>> mode in _earned)
            {
                var list = new JArray();
                foreach (FirstEarned item in mode.Value) list.Add(new JObject { ["id"] = item.Id, ["player"] = item.Player, ["on"] = item.On.DayNumber });
                earned[((int)mode.Key).ToString(System.Globalization.CultureInfo.InvariantCulture)] = list;
            }
            return new JObject { ["layout"] = Layout, ["runs"] = runs, ["earned"] = earned };
        }

        private void FromJson(JObject json)
        {
            foreach (JToken token in (JArray)CommandLog.Need(json, "runs"))
            {
                var item = (JObject)token;
                long Whole(string name) => (long)CommandLog.Need(item, name);
                _runs.Add(new RunResult
                {
                    RunId = (string)CommandLog.Need(item, "run")!, Player = (string)CommandLog.Need(item, "player")!, Mode = (GameMode)Whole("mode"), Years = (int)Whole("years"), Target = Money.FromCents(Whole("target")), HoldDays = (int)Whole("hold_days"),
                    StartingCash = Money.FromCents(Whole("starting_cash")), Difficulty = (Difficulty)Whole("difficulty"), Surprises = (bool)CommandLog.Need(item, "surprises"), Seed = CommandLog.FromHex(CommandLog.Need(item, "seed")), SavedAt = Whole("saved_at"),
                    Today = GameDate.FromDayNumber(Whole("today")), Worth = Money.FromCents(Whole("worth")), BestWorth = Money.FromCents(Whole("best_worth")), BestProfit = Money.FromCents(Whole("best_profit")), BestProperty = Money.FromCents(Whole("best_property")),
                    BestYear = Fix.FromRaw(Whole("best_year")), BestBank = Fix.FromRaw(Whole("best_bank")), IsDone = (bool)CommandLog.Need(item, "done"), DoneOn = GameDate.FromDayNumber(Whole("done_on")), DoneWorth = Money.FromCents(Whole("done_worth")),
                    DonePlace = Whole("done_place"), DaysToGoal = Whole("days_to_goal"),

                    // Files from before there were families, world events or challenges do not have these.
                    WorldEvents = (bool?)item["world_events"] ?? true,
                    Aging = (bool?)item["aging"] ?? false, EndedEarly = (bool?)item["ended_early"] ?? false, Generation = (int?)item["generation"] ?? 1,
                    Challenge = (string?)item["challenge"] ?? "", ChallengeName = (string?)item["challenge_name"] ?? "", Medal = (Medal)((int?)item["medal"] ?? 0),
                });
            }
            foreach (JProperty mode in ((JObject)CommandLog.Need(json, "earned")).Properties())
            {
                var list = new List<FirstEarned>();
                foreach (JToken token in (JArray)mode.Value) list.Add(new FirstEarned((string)token["id"]!, (string)token["player"]!, GameDate.FromDayNumber((long)token["on"]!)));
                _earned[(GameMode)int.Parse(mode.Name, System.Globalization.CultureInfo.InvariantCulture)] = list;
            }
        }
    }
}
