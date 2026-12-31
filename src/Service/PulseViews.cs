using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;

namespace Tycoon.Service
{
    /// <summary>Something so big that the app stops for a few seconds to show it. Each comes once in a run.</summary>
    public enum MomentKind
    {
        FirstMillion = 0,
        FirstSkyscraper = 1,
        GoingPublic = 2,
    }

    /// <summary>What the app answers with a sound, a moving figure or a scene, as it is right now.</summary>
    public sealed class PulseView
    {
        /// <summary>The player's newest trade, or null.</summary>
        public LastTradeView? Trade;

        /// <summary>How many lots the player owns.</summary>
        public int Lots;
        public Money Worth;

        /// <summary>The big moments that are behind the player.</summary>
        public List<MomentKind> Reached { get; } = new List<MomentKind>();
    }

    /// <summary>The newest trade in the player's account. It grows while an order is still being filled.</summary>
    public sealed class LastTradeView
    {
        /// <summary>The same for everything that one order trades.</summary>
        public string Id = "";

        /// <summary>False if nobody ordered it, such as a future that ran out.</summary>
        public bool WasOrdered;
        public string Name = "";
        public TradeSide Side;
        public long Shares;

        /// <summary>Money made or lost on whatever it closed, or zero.</summary>
        public Money Gain;

        /// <summary>The gain against what was paid, or zero where that says nothing, as with futures.</summary>
        public Fix Return;

        /// <summary>True while the rest of the order still waits for somebody to trade with.</summary>
        public bool IsOpen;
    }

    /// <summary>What the scene of a big moment says.</summary>
    public sealed class MomentView
    {
        public MomentKind Kind;
        public GameDate Today;

        /// <summary>Net worth, what the skyscraper cost, or what the company is worth.</summary>
        public Money Amount;

        /// <summary>The company or the address. Empty for the first million.</summary>
        public string Name = "";
        public string Place = "";

        /// <summary>Days since the run began.</summary>
        public long Days;
        public int Floors;

        /// <summary>What a share of the company costs, and the part of it that the player still has.</summary>
        public long Price;
        public Fix Part;
    }
}
