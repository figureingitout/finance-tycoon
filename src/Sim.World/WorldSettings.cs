using System;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Tax;

namespace Tycoon.Sim.World
{
    /// <summary>Everything needed to start a world, apart from the seed and the player's choices. Built from an era pack.</summary>
    public sealed class WorldSettings
    {
        public WorldSettings(string eraId, string contentVersion, GameDate start, MacroSettings macro, LifeSettings life, TaxRules tax)
        {
            EraId = eraId ?? throw new ArgumentNullException(nameof(eraId));
            ContentVersion = contentVersion ?? throw new ArgumentNullException(nameof(contentVersion));
            Start = start;
            Macro = macro ?? throw new ArgumentNullException(nameof(macro));
            Life = life ?? throw new ArgumentNullException(nameof(life));
            Tax = tax ?? throw new ArgumentNullException(nameof(tax));
        }

        public string EraId { get; }
        public string ContentVersion { get; }
        public GameDate Start { get; }
        public MacroSettings Macro { get; }
        public LifeSettings Life { get; }
        public TaxRules Tax { get; }
    }
}
