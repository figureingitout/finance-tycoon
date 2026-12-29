using System;
using System.Threading.Tasks;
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
        private Task<byte[]>? _making;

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

        /// <summary>
        /// Call every frame. Returns true if it saved. Most of the work happens on another thread, so that the game never stands
        /// still for it. Files are only touched here.
        /// </summary>
        public bool Update(int elapsedMilliseconds)
        {
            if (_making != null)
            {
                if (!_making.IsCompleted) return false;
                Task<byte[]> made = _making;
                _making = null;
                _store.Save(Slot, made.GetAwaiter().GetResult());
                return true;
            }
            _sinceSave = Math.Min(ShortestGap, _sinceSave + Math.Max(0, elapsedMilliseconds));
            if (_sinceSave < ShortestGap) return false;
            bool due = _game.World.CurrentTick - _savedTick >= DaysBetween * GameClock.TicksPerDay;
            if (!due && _game.ActionCount == _savedActions) return false;
            SaveFile file = Take();
            _making = Task.Run(file.ToBytes);
            return false;
        }

        /// <summary>For tests: waits until the save that was begun can be written.</summary>
        internal void Wait() => _making?.Wait();

        internal bool HasSaveReady => _making != null && _making.IsCompleted;

        /// <summary>True if anything happened since the last save.</summary>
        public bool HasChanges => _making != null || _game.World.CurrentTick != _savedTick || _game.ActionCount != _savedActions;

        /// <summary>Saves at once. A save that is still being made is older and no longer needed.</summary>
        public void SaveNow()
        {
            _making = null;
            _store.Save(Slot, Take());
        }

        private SaveFile Take()
        {
            // Counted as saved even if the disk is full, so a failure is not retried on every frame.
            _sinceSave = 0;
            _savedTick = _game.World.CurrentTick;
            _savedActions = _game.ActionCount;
            return _game.Save(_device, _clock());
        }
    }
}
