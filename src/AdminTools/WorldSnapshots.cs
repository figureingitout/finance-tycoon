using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.AdminTools
{
    /// <summary>A copy of the whole world at one moment.</summary>
    public sealed class SnapshotInfo
    {
        public string File = "";
        public string Why = "";
        public GameDate Date;
        public Money NetWorth;
        public long Tick;
    }

    /// <summary>
    /// Copies of the world to go back to. One is kept before every heavy step. Going back is itself written into the log,
    /// together with everything it undid.
    /// </summary>
    public sealed class WorldSnapshots
    {
        /// <summary>For each run. The oldest goes first.</summary>
        public const int Kept = 6;

        private const string Ending = ".world";
        private readonly string _folder;

        // Read once, because a page is drawn many times.
        private string _listed = "";
        private List<SnapshotInfo> _list = new List<SnapshotInfo>();

        public WorldSnapshots(string folder) { _folder = folder; }

        /// <returns>What went wrong, or empty.</returns>
        internal string Take(GameSession session, string why)
        {
            try
            {
                _listed = "";
                Directory.CreateDirectory(_folder);
                SaveFile file = session.Copy();
                GameWorld world = session.Game!.World;
                string name = file.Header.RunId + "_" + world.CurrentTick.ToString("D9", CultureInfo.InvariantCulture) + "_" + world.Log.Count.ToString("D9", CultureInfo.InvariantCulture) + "_" + why + Ending;
                string path = Path.Combine(_folder, name), half = path + ".half";
                System.IO.File.WriteAllBytes(half, file.ToBytes());
                if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
                System.IO.File.Move(half, path);
                string[] all = Files(file.Header.RunId);
                Array.Sort(all, (a, b) => System.IO.File.GetLastWriteTimeUtc(b).CompareTo(System.IO.File.GetLastWriteTimeUtc(a)));
                for (int i = Kept; i < all.Length; i++) System.IO.File.Delete(all[i]);
                return "";
            }
            catch (Exception error) when (IsExpected(error))
            {
                return "No copy of the world could be kept: " + error.Message;
            }
        }

        private string[] Files(string run) => Directory.Exists(_folder) ? Directory.GetFiles(_folder, run + "_*" + Ending) : Array.Empty<string>();

        /// <summary>Copies of one run, the latest point in game time first. Damaged ones are left out.</summary>
        internal List<SnapshotInfo> List(string run)
        {
            if (_listed == run) return _list;
            var found = new List<SnapshotInfo>();
            foreach (string path in Files(run))
            {
                string[] parts = Path.GetFileNameWithoutExtension(path).Split('_');
                if (parts.Length != 4 || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out long tick)) continue;
                try
                {
                    SaveHeader header = SaveFile.ReadHeader(System.IO.File.ReadAllBytes(path));
                    found.Add(new SnapshotInfo { File = Path.GetFileName(path), Why = parts[3], Date = header.GameDate, NetWorth = header.NetWorth, Tick = tick });
                }
                catch (Exception error) when (IsExpected(error))
                {
                    // Not worth offering.
                }
            }
            found.Sort((a, b) => string.CompareOrdinal(b.File, a.File));
            _listed = run;
            _list = found;
            return found;
        }

        internal string GoBack(GameSession session, string file, OwnerReason reason)
        {
            try
            {
                GameWorld now = session.Game!.World;
                SaveFile earlier = SaveFile.FromBytes(System.IO.File.ReadAllBytes(Path.Combine(_folder, Path.GetFileName(file))));
                string problem = Take(session, "before going back");
                if (problem.Length > 0) return problem;
                LocalGameService game = session.GoBackTo(earlier);
                (long count, string owner, string seal) = OwnerLog.Since(now, game.World);
                CommandResult noted = new AdminConsole(game).Do(reason, new NoteRollback(now.Today, count, seal, owner));
                session.Save();
                return noted.Message;
            }
            catch (Exception error) when (IsExpected(error))
            {
                return "That copy cannot be used: " + error.Message;
            }
        }

        private static bool IsExpected(Exception error) => error is InvalidDataException || error is IOException || error is UnauthorizedAccessException;
    }
}
