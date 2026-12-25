using System;
using System.Collections.Generic;
using System.IO;

namespace Tycoon.Service
{
    /// <summary>
    /// A folder that a cloud service keeps the same on all of a player's devices. iCloud is one; another store's
    /// cloud can stand in for it.
    /// </summary>
    public interface ICloudFolder
    {
        /// <summary>
        /// False when the player is signed out, or while anything in the folder is still unknown or downloading.
        /// Syncing sooner could replace a newer copy that has not arrived yet.
        /// </summary>
        bool IsReady { get; }

        /// <summary>Goes up whenever the folder may have changed.</summary>
        int Changes { get; }

        /// <summary>Names of the files that are fully downloaded.</summary>
        IReadOnlyList<string> Names();

        byte[]? Read(string name);
        void Write(string name, byte[] bytes);
        void Delete(string name);
    }

    /// <summary>Two copies of a run that both moved on. Only the player can choose between them.</summary>
    public sealed class CloudConflict
    {
        public readonly int Slot;
        public readonly SaveHeader Here;
        public readonly SaveHeader Cloud;

        public CloudConflict(int slot, SaveHeader here, SaveHeader cloud)
        {
            Slot = slot;
            Here = here;
            Cloud = cloud;
        }
    }

    /// <summary>How the run being played compares with its copy in the cloud.</summary>
    public enum OpenRunState
    {
        InStep = 0,

        /// <summary>Another device carried on from here.</summary>
        NewerInCloud = 1,

        /// <summary>Both devices moved on. The player chooses after leaving the run.</summary>
        Diverged = 2,
    }

    public enum CloudChoice
    {
        KeepHere = 1,
        KeepCloud = 2,
        KeepBoth = 3,
    }

    /// <summary>
    /// Keeps save slots and the cloud in step. A copy that simply continues another replaces it. Copies that
    /// moved on separately are both left alone until the player chooses. Clocks are never trusted for this.
    /// </summary>
    public sealed class CloudSync
    {
        // Left behind when a run is deleted, so that another device does not bring it back.
        private const string DeletedEnding = ".deleted";

        private readonly SaveStore _store;
        private readonly ICloudFolder _cloud;
        private readonly string _device;

        public CloudSync(SaveStore store, ICloudFolder cloud, string device)
        {
            _store = store;
            _cloud = cloud;
            _device = device;
        }

        public bool IsReady => _cloud.IsReady;

        /// <summary>Found by the latest sync.</summary>
        public List<CloudConflict> Conflicts { get; } = new List<CloudConflict>();

        /// <summary>Found by the latest sync.</summary>
        public OpenRunState OpenRun { get; private set; }

        /// <param name="openSlot">The run being played. The cloud never replaces it. 0 if none is open.</param>
        public void Run(int openSlot)
        {
            Conflicts.Clear();
            OpenRun = OpenRunState.InStep;
            if (!_cloud.IsReady) return;
            var names = new List<string>(_cloud.Names());
            var here = new List<string>();
            foreach (SlotInfo slot in _store.List())
            {
                // Only a good save is sent. A damaged one must never replace a good copy in the cloud.
                if (slot.Header == null) continue;
                here.Add(slot.Header.RunId);
                if (names.Contains(slot.Header.RunId + DeletedEnding)) continue;
                SyncSlot(slot, names, slot.Slot == openSlot);
            }
            foreach (string name in names)
            {
                if (!name.EndsWith(GameSession.FileEnding, StringComparison.Ordinal)) continue;
                string run = name.Substring(0, name.Length - GameSession.FileEnding.Length);
                if (here.Contains(run) || names.Contains(run + DeletedEnding)) continue;
                SaveFile? file = ReadCloud(run);
                int free = _store.FreeSlot();
                if (file != null && file.Header.RunId == run && free != 0) _store.Save(free, file);
            }
        }

        public void Resolve(CloudConflict conflict, CloudChoice choice)
        {
            SaveFile here = _store.Load(conflict.Slot).File;
            SaveFile cloud = ReadCloud(conflict.Here.RunId) ?? throw new InvalidDataException("The iCloud copy cannot be read right now. Try again later.");
            if (choice == CloudChoice.KeepBoth)
            {
                int free = _store.FreeSlot();
                if (free == 0) throw new InvalidDataException("Every save slot is in use. Delete a run first.");
                SaveFile separate = ReadCloud(conflict.Here.RunId)!;
                separate.Header.BecomeSeparateRun();
                _store.Save(free, separate);
                Send(separate);
            }
            SaveFile kept = choice == CloudChoice.KeepCloud ? cloud : here;
            kept.Header.Outrank(choice == CloudChoice.KeepCloud ? here.Header : cloud.Header, _device);
            _store.Save(conflict.Slot, kept);
            Send(kept);
            Conflicts.Remove(conflict);
        }

        /// <summary>Call after the player deletes a run here. Copies on other devices stay, but stop syncing.</summary>
        public void Forget(string runId)
        {
            if (!_cloud.IsReady) return;
            _cloud.Write(runId + DeletedEnding, new byte[] { (byte)'x' });
            _cloud.Delete(runId + GameSession.FileEnding);
        }

        private void SyncSlot(SlotInfo slot, List<string> names, bool isOpen)
        {
            SaveHeader mine = slot.Header!;
            SaveFile? cloud = names.Contains(mine.RunId + GameSession.FileEnding) ? ReadCloud(mine.RunId) : null;
            switch (cloud == null ? SaveOrder.FirstIsNewer : SaveHeader.Compare(mine, cloud.Header))
            {
                case SaveOrder.FirstIsNewer:
                    Send(_store.Load(slot.Slot).File);
                    break;
                case SaveOrder.SecondIsNewer:
                    if (isOpen) OpenRun = OpenRunState.NewerInCloud;
                    else _store.Save(slot.Slot, cloud!);
                    break;
                case SaveOrder.Diverged:
                    if (isOpen) OpenRun = OpenRunState.Diverged;
                    else Conflicts.Add(new CloudConflict(slot.Slot, mine, cloud!.Header));
                    break;
            }
        }

        private void Send(SaveFile file) => _cloud.Write(file.Header.RunId + GameSession.FileEnding, file.ToBytes());

        /// <summary>Returns null if the copy is missing or damaged. A damaged one is replaced by the next good save.</summary>
        private SaveFile? ReadCloud(string run)
        {
            byte[]? bytes = _cloud.Read(run + GameSession.FileEnding);
            if (bytes == null) return null;
            // A copy from a newer version of the game must be left alone, not overwritten.
            if (SaveFile.IsFromNewerVersion(bytes)) throw new InvalidDataException("A run in iCloud was saved by a newer version of the game. Update the game on this device.");
            try
            {
                return SaveFile.FromBytes(bytes);
            }
            catch (InvalidDataException)
            {
                return null;
            }
        }
    }
}
