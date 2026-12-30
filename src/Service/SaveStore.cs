using System;
using System.Collections.Generic;
using System.IO;

namespace Tycoon.Service
{
    /// <summary>The few file actions saving needs. Tests swap this out to break it at every step.</summary>
    public interface ISaveDisk
    {
        /// <summary>Returns null if the file does not exist.</summary>
        byte[]? Read(string path);

        /// <summary>Returns only once the bytes are really on the disk.</summary>
        void Write(string path, byte[] bytes);

        /// <summary>Moves a file, replacing any file already there, in one step.</summary>
        void Move(string from, string to);
        void Delete(string path);
    }

    public sealed class SaveDisk : ISaveDisk
    {
        public byte[]? Read(string path) => File.Exists(path) ? File.ReadAllBytes(path) : null;

        public void Write(string path, byte[] bytes)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
            file.Write(bytes, 0, bytes.Length);
            file.Flush(true);
        }

        public void Move(string from, string to)
        {
            if (File.Exists(to)) File.Replace(from, to, null);
            else File.Move(from, to);
        }

        public void Delete(string path) => File.Delete(path);
    }

    public enum SlotState
    {
        Empty = 0,
        Good = 1,

        /// <summary>The newest save is damaged, but the one before it is fine.</summary>
        BackupOnly = 2,
        Damaged = 3,
    }

    public readonly struct SlotInfo
    {
        public readonly int Slot;
        public readonly SlotState State;

        /// <summary>Null when the slot is empty or damaged.</summary>
        public readonly SaveHeader? Header;

        public SlotInfo(int slot, SlotState state, SaveHeader? header)
        {
            Slot = slot;
            State = state;
            Header = header;
        }
    }

    public readonly struct LoadedSave
    {
        public readonly SaveFile File;

        /// <summary>Empty, or a sentence to show if the newest save was damaged and an older one was used.</summary>
        public readonly string Warning;

        public LoadedSave(SaveFile file, string warning)
        {
            File = file;
            Warning = warning;
        }
    }

    /// <summary>
    /// Save slots in one folder. Each save is written to a new file, read back and checked, and only then
    /// swapped in, while the save before it becomes the backup. A crash at any point leaves at least one good save.
    /// </summary>
    public sealed class SaveStore
    {
        public const int Slots = 8;

        private readonly string _folder;
        private readonly ISaveDisk _disk;

        public SaveStore(string folder, ISaveDisk? disk = null)
        {
            _folder = folder;
            _disk = disk ?? new SaveDisk();
            Records = new RecordBook(Path.Combine(folder, "records.json"), _disk);
        }

        /// <summary>The best runs on this device. Deleting a run does not take it out.</summary>
        public RecordBook Records { get; }

        public IReadOnlyList<SlotInfo> List()
        {
            var slots = new List<SlotInfo>();
            for (int slot = 1; slot <= Slots; slot++) slots.Add(Look(slot));
            return slots;
        }

        public SlotInfo Look(int slot)
        {
            bool any = false;
            string[] places = Places(slot);
            for (int i = 0; i < places.Length; i++)
            {
                try
                {
                    byte[]? bytes = _disk.Read(places[i]);
                    if (bytes == null) continue;
                    any = true;
                    return new SlotInfo(slot, i == 0 ? SlotState.Good : SlotState.BackupOnly, SaveFile.ReadHeader(bytes));
                }
                catch (Exception error) when (IsUnreadable(error))
                {
                    any = true;
                }
            }
            return new SlotInfo(slot, any ? SlotState.Damaged : SlotState.Empty, null);
        }

        /// <summary>The first free slot, or 0 if every slot is in use.</summary>
        public int FreeSlot()
        {
            for (int slot = 1; slot <= Slots; slot++)
            {
                if (Look(slot).State == SlotState.Empty) return slot;
            }
            return 0;
        }

        public void Save(int slot, SaveFile save) => Save(slot, save.ToBytes());

        /// <param name="bytes">From <see cref="SaveFile.ToBytes"/>.</param>
        internal void Save(int slot, byte[] bytes)
        {
            _disk.Write(Next(slot), bytes);
            byte[]? check = _disk.Read(Next(slot));
            if (check == null || !Same(check, bytes)) throw new IOException("The game could not be saved. Your last save is still there.");

            // A damaged save must never push out a good backup.
            if (IsGood(Main(slot))) _disk.Move(Main(slot), Backup(slot));
            _disk.Move(Next(slot), Main(slot));
        }

        /// <summary>Loads the newest good save. Throws <see cref="InvalidDataException"/> if there is none.</summary>
        public LoadedSave Load(int slot)
        {
            string? problem = null;
            foreach (string place in Places(slot))
            {
                try
                {
                    byte[]? bytes = _disk.Read(place);
                    if (bytes == null) continue;
                    SaveFile file = SaveFile.FromBytes(bytes);
                    return new LoadedSave(file, problem == null ? "" : "Your newest save was damaged, so the one before it was opened.");
                }
                catch (Exception error) when (IsUnreadable(error))
                {
                    problem ??= error.Message;
                }
            }
            throw new InvalidDataException(problem ?? "This slot is empty.");
        }

        /// <summary>Removes a run and its backup. The player must have confirmed this.</summary>
        public void Delete(int slot)
        {
            foreach (string place in Places(slot)) _disk.Delete(place);
        }

        /// <summary>Copies a save to a file the player can keep or send.</summary>
        public void Export(int slot, string path) => _disk.Write(path, Load(slot).File.ToBytes());

        /// <summary>Checks a file and puts it in an empty slot. Never replaces a run.</summary>
        public SaveHeader Import(string path, int slot)
        {
            byte[] bytes = _disk.Read(path) ?? throw new InvalidDataException("That file does not exist.");
            return ImportBytes(bytes, slot);
        }

        public SaveHeader ImportBytes(byte[] bytes, int slot)
        {
            SaveFile file = SaveFile.FromBytes(bytes);
            if (Look(slot).State != SlotState.Empty) throw new InvalidDataException("That slot is already in use.");
            foreach (SlotInfo other in List())
            {
                // Two slots must never claim to be the same run, or syncing could not tell them apart.
                if (other.Header != null && other.Header.RunId == file.Header.RunId) file.Header.BecomeSeparateRun();
            }
            Save(slot, file);
            return file.Header;
        }

        private bool IsGood(string path)
        {
            try
            {
                byte[]? bytes = _disk.Read(path);
                if (bytes == null) return false;
                SaveFile.ReadHeader(bytes);
                return true;
            }
            catch (Exception error) when (IsUnreadable(error))
            {
                return false;
            }
        }

        private static bool IsUnreadable(Exception error) =>
            error is InvalidDataException || error is IOException || error is UnauthorizedAccessException;

        /// <summary>Where to look, best first. The middle one only matters after a crash between the two swaps.</summary>
        private string[] Places(int slot) => new[] { Main(slot), Next(slot), Backup(slot) };

        private string Main(int slot) => Name(slot, ".save");
        private string Next(int slot) => Name(slot, ".new");
        private string Backup(int slot) => Name(slot, ".backup");

        private string Name(int slot, string ending)
        {
            if (slot < 1 || slot > Slots) throw new ArgumentOutOfRangeException(nameof(slot));
            return Path.Combine(_folder, "slot-" + slot + ending);
        }

        private static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i]) return false;
            }
            return true;
        }
    }
}
