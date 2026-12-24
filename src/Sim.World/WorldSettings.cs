using System;
using Tycoon.Sim.Core;
using Tycoon.Sim.Macro;

namespace Tycoon.Sim.World
{
    /// <summary>Everything needed to start a world, apart from the seed. Built from an era pack.</summary>
    public sealed class WorldSettings
    {
        public WorldSettings(string eraId, string contentVersion, GameDate start, Money startingCash, MacroSettings macro)
        {
            EraId = eraId ?? throw new ArgumentNullException(nameof(eraId));
            ContentVersion = contentVersion ?? throw new ArgumentNullException(nameof(contentVersion));
            Start = start;
            StartingCash = startingCash;
            Macro = macro ?? throw new ArgumentNullException(nameof(macro));
        }

        public string EraId { get; }
        public string ContentVersion { get; }
        public GameDate Start { get; }
        public Money StartingCash { get; }
        public MacroSettings Macro { get; }
    }
}
