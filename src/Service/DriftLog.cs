using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>
    /// Fingerprints every module once a game day. Comparing two logs names the first day and module that
    /// differ. Meant for debug builds and tests, because it re-reads the whole state each time.
    /// </summary>
    public sealed class DriftLog
    {
        private readonly List<(GameDate Date, IReadOnlyList<ModuleHash> Modules)> _days = new List<(GameDate, IReadOnlyList<ModuleHash>)>();

        public int Days => _days.Count;

        /// <summary>Call after each tick. Only the first hour of a day is recorded.</summary>
        public void Observe(GameWorld world)
        {
            if (world.Hour != 0) return;
            _days.Add((world.Today, world.ModuleHashes()));
        }

        /// <summary>Describes the first difference, or returns null if the logs agree.</summary>
        public static string? FirstDifference(DriftLog a, DriftLog b)
        {
            int shared = a._days.Count < b._days.Count ? a._days.Count : b._days.Count;
            for (int day = 0; day < shared; day++)
            {
                IReadOnlyList<ModuleHash> left = a._days[day].Modules, right = b._days[day].Modules;
                if (a._days[day].Date != b._days[day].Date || left.Count != right.Count)
                    return "The two runs do not cover the same days or modules.";
                for (int m = 0; m < left.Count; m++)
                {
                    if (left[m].Module != right[m].Module || left[m].Hash != right[m].Hash)
                        return a._days[day].Date + ": " + left[m].Module + " differs";
                }
            }
            return a._days.Count == b._days.Count ? null : "One run is longer than the other.";
        }
    }
}
