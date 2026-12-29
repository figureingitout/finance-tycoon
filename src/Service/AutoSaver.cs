using System;
using Tycoon.Sim.Core;

namespace Tycoon.Service
{
    /// <summary>
    /// Saves by itself every other game day, which is every two minutes, and soon after anything the player does. The app also calls
    /// <see cref="SaveNow"/> when it goes to the background.
    /// </summary>
    public sealed class AutoSaver
    {
        /// <summary>Several quick taps become one save.</summary>
        public const int ShortestGap = 3_000;

        private const int DaysBetween = 2;

        private readonly LocalGameService _game;
        private readonly SaveStore _store;
        private readonly string _device;
        private readonly Func<long> _clock;
        private long _savedTick;
        private long _savedActions;
        private int _sinceSave;

        /// <param name="device">A name for this device that never changes, so copies from two devices can be told apart.</param>
        /// <param name="clock">The device's time in milliseconds since 1970.</param>
        public AutoSaver(LocalGameService game, SaveStore store, int slot, string device, Func<long> clock)
        {
            _game = game;
            _store = store;
            Slot = slot;
            _device = device;
            _clock = clock;
            _savedTick = game.World.CurrentTick;
            _savedActions = game.ActionCount;
        }

        public int Slot { get; }

        /// <summary>Call every frame. Returns true if it saved.</summary>
        public bool Update(int elapsedMilliseconds)
        {
            _sinceSave = Math.Min(ShortestGap, _sinceSave + Math.Max(0, elapsedMilliseconds));
            if (_sinceSave < ShortestGap) return false;
            bool due = _game.World.CurrentTick - _savedTick >= DaysBetween * GameClock.TicksPerDay;
            if (!due && _game.ActionCount == _savedActions) return false;
            SaveNow();
            return true;
        }

        /// <summary>True if anything happened since the last save.</summary>
        public bool HasChanges => _game.World.CurrentTick != _savedTick || _game.ActionCount != _savedActions;

        public void SaveNow()
        {
            // Counted as saved even if the disk is full, so a failure is not retried on every frame.
            _sinceSave = 0;
            _savedTick = _game.World.CurrentTick;
            _savedActions = _game.ActionCount;
            _store.Save(Slot, _game.Save(_device, _clock()));
        }
    }
}
