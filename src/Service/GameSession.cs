using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Tycoon.Content;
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
        private AutoSaver? _saver;

        /// <param name="device">A name for this device that never changes.</param>
        /// <param name="clock">The device's time in milliseconds since 1970.</param>
        /// <param name="sharedFolder">Where copies are written and looked for. The player can see it in the Files app.</param>
        public GameSession(EraPack pack, SaveStore store, string device, Func<long> clock, string sharedFolder)
        {
            _pack = pack;
            _store = store;
            _device = device;
            _clock = clock;
            _sharedFolder = sharedFolder;
        }

        public EraPack Pack => _pack;

        /// <summary>Null when no run is open.</summary>
        public LocalGameService? Game { get; private set; }
        public int Slot => _saver == null ? 0 : _saver.Slot;

        /// <summary>What went wrong with the latest save, or empty if it worked.</summary>
        public string SaveProblem { get; private set; } = "";

        /// <summary>What happened while the app was closed, until the player has seen it.</summary>
        public AwayReport? Away { get; set; }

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
            Save();
            _saver = null;
            Game = null;
            Away = null;
        }

        /// <summary>Call every frame. Returns how many game hours passed.</summary>
        public int Update(int elapsedMilliseconds)
        {
            if (Game == null) return 0;
            int hours = Game.Update(elapsedMilliseconds);
            Guarded(() =>
            {
                if (_saver!.Update(elapsedMilliseconds)) SaveProblem = "";
            });
            return hours;
        }

        /// <summary>Call when the app goes to the background, which may be the last chance to save.</summary>
        public void Save()
        {
            if (_saver == null) return;
            SaveProblem = "";
            Guarded(_saver.SaveNow);
        }

        /// <summary>Call when the app returns from the background.</summary>
        public void ComeBack()
        {
            AwayReport? report = Game?.CatchUp(_clock());
            if (report == null) return;
            Away = report;
            Save(); // So that a crash now cannot run the same time twice.
        }

        public string Delete(int slot)
        {
            if (slot == Slot)
            {
                _saver = null;
                Game = null;
                Away = null;
            }
            return Try(() => { _store.Delete(slot); return "The run was deleted."; });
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
            return Try(() => { _store.Export(Slot, Path.Combine(_sharedFolder, file)); return "Saved a copy named " + file + "."; });
        }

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

        private static string AllSlotsUsed => "All " + SaveStore.Slots + " save slots are in use. Delete a run first.";

        private void Use(LocalGameService game, int slot)
        {
            Game = game;
            _saver = new AutoSaver(game, _store, slot, _device, _clock);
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
