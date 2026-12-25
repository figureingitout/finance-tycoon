using System;
using System.Diagnostics;
using System.IO;
using Tycoon.Content;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>Part of the phone's self-test: saves a long game on the real disk, damages it, and gets it back.</summary>
    public static class SaveCheck
    {
        /// <param name="folder">An empty folder to use. It is deleted afterward.</param>
        /// <returns>A sentence with the size and times.</returns>
        /// <exception cref="InvalidDataException">Saving or loading did not work.</exception>
        public static string Run(EraPack pack, string folder)
        {
            GameWorld world = ScriptedRun.Play(1, pack.Settings, 2);
            var header = new SaveHeader { RunId = "check", PlayerName = "Check", EraId = pack.Id, EraName = pack.Name, Seed = world.Seed, GameDate = world.Today };
            var store = new SaveStore(folder);
            try
            {
                store.Save(1, SaveFile.Create(header, world, new RunRecord(), false));
                var timer = Stopwatch.StartNew();
                store.Save(1, SaveFile.Create(header, world, new RunRecord(), false));
                long saving = timer.ElapsedMilliseconds;
                string newest = Path.Combine(folder, "slot-1.save");
                long size = new FileInfo(newest).Length;

                timer.Restart();
                Expect(store.Load(1).File.Restore(pack).StateHash() == world.StateHash(), "The loaded game is different.");
                long loading = timer.ElapsedMilliseconds;

                File.WriteAllText(newest, "damaged");
                LoadedSave older = store.Load(1);
                Expect(older.Warning.Length > 0 && older.File.Restore(pack).StateHash() == world.StateHash(), "The backup did not work.");
                return "Saves passed: " + size / 1024 + " KB, saved in " + saving + " ms, opened in " + loading + " ms, backup works.";
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        private static void Expect(bool good, string problem)
        {
            if (!good) throw new InvalidDataException(problem);
        }
    }
}
