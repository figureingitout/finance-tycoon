using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Tycoon.Content;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>
    /// The run that is open now, and everything around it: starting, opening, saving, time away, and copies in and
    /// out. Problems come back as sentences to show, so a full disk or a bad file never stops the app.
    /// </summary>
    public sealed class GameSession
    {
        public const string FileEnding = ".tycoonsave";

        private readonly EraPack _pack;
        private readonly SaveStore _store;
        private readonly string _device;
        private readonly Func<long> _clock;
        private readonly string _sharedFolder;
        private readonly ICloudFolder? _cloudFolder;
        private readonly CloudSync? _cloud;
        private AutoSaver? _saver;
        private bool _cloudWasReady;
        private int _cloudSeen;

        /// <param name="device">A name for this device that never changes.</param>
        /// <param name="clock">The device's time in milliseconds since 1970.</param>
        /// <param name="sharedFolder">Where copies are written and looked for. The player can see it in the Files app.</param>
        /// <param name="cloud">Null where there is no cloud to sync with.</param>
        public GameSession(EraPack pack, SaveStore store, string device, Func<long> clock, string sharedFolder, ICloudFolder? cloud = null)
        {
            _cloudFolder = cloud;
            _cloud = cloud == null ? null : new CloudSync(store, cloud, device);
            _pack = pack;
            _store = store;
            _device = device;
            _clock = clock;
            _sharedFolder = sharedFolder;
        }

        public EraPack Pack => _pack;

        /// <summary>Null where the player reaches the shared folder without the game's help, as on the iPhone.</summary>
        public IPhoneFiles? Files { get; set; }

        /// <summary>Null when no run is open.</summary>
        public LocalGameService? Game { get; private set; }
        /// <summary>Stays the same for as long as a run exists. Empty when no run is open.</summary>
        public string RunId => Game?.RunId ?? "";
        public int Slot => _saver == null ? 0 : _saver.Slot;

        /// <summary>Changes whenever something on the pages may have: every game minute while time runs slowly, every quarter of an hour while it hurries to the opening bell, or else every game hour.</summary>
        public long Moment => Game == null ? 0 : Game.World.CurrentTick * 60 + (Game.IsSlow ? Game.World.Minute : Game.IsHurrying ? Game.World.Minute / 15 * 15 : 0);

        /// <summary>What went wrong with the latest save, or empty if it worked.</summary>
        public string SaveProblem { get; private set; } = "";

        /// <summary>What happened while the app was closed, until the player has seen it.</summary>
        public AwayReport? Away { get; set; }

        /// <summary>False where the game cannot sync at all, such as on a PC without a cloud folder.</summary>
        public bool HasCloud => _cloud != null;
        public bool CloudReady => _cloudFolder != null && _cloudFolder.IsReady;

        /// <summary>Goes up with every sync, so that a screen knows to refresh.</summary>
        public int SyncCount { get; private set; }

        /// <summary>What went wrong with the latest sync, or empty if it worked.</summary>
        public string CloudProblem { get; private set; } = "";
        public IReadOnlyList<CloudConflict> Conflicts => _cloud == null ? (IReadOnlyList<CloudConflict>)Array.Empty<CloudConflict>() : _cloud.Conflicts;
        public OpenRunState OpenRun => _cloud == null || Game == null ? OpenRunState.InStep : _cloud.OpenRun;

        public IReadOnlyList<SlotInfo> Slots() => _store.List();

        public string Start(ulong seed, RunRules rules)
        {
            string? problem = rules.Problem();
            if (problem != null) return problem;
            int slot = _store.FreeSlot();
            if (slot == 0) return AllSlotsUsed;
            Close();
            Use(new LocalGameService(seed, _pack, rules), slot);
            Save();
            return "";
        }

        public string Open(int slot)
        {
            try
            {
                LoadedSave loaded = _store.Load(slot);
                LocalGameService game = LocalGameService.Open(loaded.File, _pack);
                Close();
                Use(game, slot);
                ComeBack();
                return loaded.Warning;
            }
            catch (Exception error) when (IsExpected(error))
            {
                return error.Message;
            }
        }

        /// <summary>Saves and leaves the open run.</summary>
        public void Close()
        {
            if (Game == null) return;
            Save();
            Leave();
            Sync();
        }

        private void Leave()
        {
            _saver = null;
            Game = null;
            Away = null;
        }

        /// <summary>Call every frame. Returns how many game hours passed.</summary>
        public int Update(int elapsedMilliseconds)
        {
            if (_cloudFolder != null && (_cloudFolder.IsReady != _cloudWasReady || _cloudFolder.Changes != _cloudSeen)) Sync();
            if (Game == null) return 0;
            int hours = Game.Update(elapsedMilliseconds);
            Guarded(() =>
            {
                if (!_saver!.Update(elapsedMilliseconds)) return;
                SaveProblem = "";
                NoteRun(false);
            });
            return hours;
        }

        /// <summary>Call when the app goes to the background, which may be the last chance to save.</summary>
        public void Save()
        {
            if (_saver == null) return;
            SaveProblem = "";
            Guarded(() =>
            {
                _saver.SaveNow();
                NoteRun(true);
            });
        }

        /// <summary>Puts the open run in the tables of best runs. The file is only written now and then, because it is small news.</summary>
        private void NoteRun(bool write)
        {
            _store.Records.Note(Game!.Result(_clock()));
            if (write) _store.Records.Save();
        }

        /// <summary>The best runs on this device, with the open one as it is now.</summary>
        public RecordBook Records()
        {
            if (Game != null) NoteRun(false);
            return _store.Records;
        }

        /// <summary>Call when the app goes to the background: saves, then sends the run to the cloud.</summary>
        public void Pause()
        {
            // An untouched run is not saved again, or it would look as if two devices had both moved on. Time away
            // counts from the last save, so with that setting on it always saves.
            if (_saver != null && (_saver.HasChanges || SaveProblem.Length > 0 || Game!.CatchUpAllowed)) Save();
            Sync();
        }

        /// <summary>Brings saves and the cloud in step. Never touches the run being played.</summary>
        public void Sync()
        {
            if (_cloud == null) return;
            SyncCount++;
            _cloudWasReady = _cloudFolder!.IsReady;
            _cloudSeen = _cloudFolder.Changes;
            CloudProblem = Try(() => { _cloud.Run(Slot); return ""; });
        }

        /// <summary>Settles two copies of a run that both moved on.</summary>
        public string Resolve(CloudConflict conflict, CloudChoice choice) => Try(() =>
        {
            _cloud!.Resolve(conflict, choice);
            return choice == CloudChoice.KeepBoth ? "Both copies are kept, as two runs." : "The copy you chose is kept.";
        });

        /// <summary>Swaps the open run for the copy another device carried on with.</summary>
        public string OpenNewer()
        {
            if (OpenRun != OpenRunState.NewerInCloud) return "This is already the newest copy.";
            int slot = Slot;
            Leave();
            Sync();
            string problem = Open(slot);
            return problem.Length > 0 ? problem : CloudProblem;
        }

        /// <summary>Call when the app returns from the background.</summary>
        public void ComeBack()
        {
            AwayReport? report = Game?.CatchUp(_clock());
            if (report == null) return;

            // After a short break there is often nothing to tell. A summary that is still open stays.
            if (Tells(report)) Away = report;
            Save(); // So that a crash now cannot run the same time twice.
        }

        private static bool Tells(AwayReport report) => report.Days > 0 || report.StoppedEarly || report.Yours.Exists(item => item.Kind != NoticeKind.Quiet);

        /// <summary>
        /// What will happen while the app is closed, worked out on a copy of the run as it was just saved. Null if no run
        /// is open or it could not be saved.
        /// </summary>
        public AwayForecast? Foresee()
        {
            if (Game == null || SaveProblem.Length > 0) return null;
            if (!Game.CatchUpAllowed) return new AwayForecast();
            AwayForecast? forecast = null;
            Try(() => { forecast = LocalGameService.Open(_store.Load(Slot).File, _pack).Foresee(); return ""; });
            return forecast;
        }

        /// <summary>The slot of a run, or 0 if it is not on this device.</summary>
        public int SlotOf(string run)
        {
            foreach (SlotInfo item in _store.List()) if (item.Header?.RunId == run) return item.Slot;
            return 0;
        }

        public string Delete(int slot)
        {
            if (slot == Slot) Leave();
            return Try(() =>
            {
                string? run = _store.Look(slot).Header?.RunId;
                _store.Delete(slot);
                if (run != null) _cloud?.Forget(run);
                return "The run was deleted.";
            });
        }

        /// <summary>Writes a copy of the open run where the player can find it.</summary>
        public string SaveCopy()
        {
            if (Game == null) return "Open a run first.";
            Save();
            if (SaveProblem.Length > 0) return SaveProblem;
            SaveHeader header = _store.Look(Slot).Header!;
            var name = new StringBuilder();
            foreach (char letter in header.PlayerName)
            {
                if (char.IsLetterOrDigit(letter) || letter == ' ') name.Append(letter);
            }
            string file = (name.ToString().Trim() + " " + header.GameDate).Trim() + FileEnding;
            return Try(() => { _store.Export(Slot, Path.Combine(_sharedFolder, file)); return Files == null ? "Saved a copy named " + file + "." : HandOver(file); });
        }

        /// <summary>Writes some text where the player can find it.</summary>
        public string SaveText(string file, string text) => Try(() =>
        {
            Directory.CreateDirectory(_sharedFolder);
            File.WriteAllText(Path.Combine(_sharedFolder, file), text);
            return Files == null ? "Saved as " + file + ", in this game's folder in the Files app." : HandOver(file);
        });

        private string HandOver(string file) => Files!.HandOver(Path.Combine(_sharedFolder, file)) ? "Saved as " + file + ", in the Downloads folder." : "The file could not be put into the Downloads folder. Is the phone full?";

        /// <summary>Names of save files waiting in the shared folder.</summary>
        public IReadOnlyList<string> Copies()
        {
            var names = new List<string>();
            Try(() =>
            {
                if (!Directory.Exists(_sharedFolder)) return "";
                foreach (string path in Directory.GetFiles(_sharedFolder, "*" + FileEnding)) names.Add(Path.GetFileName(path));
                names.Sort(StringComparer.Ordinal);
                return "";
            });
            return names;
        }

        /// <summary>Checks a copy and adds it as a new run. Existing runs are never replaced.</summary>
        public string Import(string file) => Try(() =>
        {
            int slot = _store.FreeSlot();
            return slot == 0 ? AllSlotsUsed : "Added " + _store.Import(Path.Combine(_sharedFolder, file), slot).PlayerName + "'s run.";
        });

        /// <summary>Names of files with new companies in the shared folder.</summary>
        public IReadOnlyList<string> Packs()
        {
            var names = new List<string>();
            Try(() =>
            {
                if (!Directory.Exists(_sharedFolder)) return "";
                foreach (string path in Directory.GetFiles(_sharedFolder))
                {
                    string end = Path.GetExtension(path).ToLowerInvariant();
                    if (end == ".csv" || end == ".json") names.Add(Path.GetFileName(path));
                }
                names.Sort(StringComparer.Ordinal);
                return "";
            });
            return names;
        }

        /// <summary>Reads a file with new companies. Lists every problem and returns null if anything is wrong.</summary>
        public LaunchPack? ReadPack(string file, List<PackProblem> problems)
        {
            if (Path.GetFileName(file) == file && _pack.Settings.Goods != null) return LaunchPack.Read(new FolderPackFiles(_sharedFolder), file, _pack.Settings.Goods.Settings, problems);
            problems.Add(new PackProblem(file, 0, "this file cannot be used"));
            return null;
        }

        private static string AllSlotsUsed => "All " + SaveStore.Slots + " save slots are in use. Delete a run first.";

        private void Use(LocalGameService game, int slot)
        {
            Game = game;
            game.UseClock(_clock);
            _saver = new AutoSaver(game, _store, slot, _device, _clock);
        }

        /// <summary>The run as it is now, for a copy that is kept outside the save slots.</summary>
        internal SaveFile Copy() => Game!.Save(_device, _clock());

        /// <summary>Carries on with an earlier copy of the open run, in the same slot. Every device then takes this one for the newest.</summary>
        internal LocalGameService GoBackTo(SaveFile earlier)
        {
            earlier.Header.Outrank(Copy().Header, _device);
            LocalGameService game = LocalGameService.Open(earlier, _pack);
            int slot = Slot;
            Leave();
            Use(game, slot);
            return game;
        }

        private void Guarded(Action save)
        {
            try
            {
                save();
            }
            catch (Exception error) when (IsExpected(error))
            {
                SaveProblem = "Saving failed: " + error.Message;
            }
        }

        private static string Try(Func<string> action)
        {
            try
            {
                return action();
            }
            catch (Exception error) when (IsExpected(error))
            {
                return error.Message;
            }
        }

        private static bool IsExpected(Exception error) =>
            error is InvalidDataException || error is IOException || error is UnauthorizedAccessException;
    }
}
