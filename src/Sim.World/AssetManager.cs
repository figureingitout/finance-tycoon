using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;

namespace Tycoon.Sim.World
{
    /// <summary>
    /// A business that makes funds and takes them public. Anybody can buy its funds on the exchange. It never trades on its own
    /// account and has no part of what buyers gain. All it earns is a small fee, so it lives from how much money is in its funds.
    /// </summary>
    public sealed class AssetManager
    {
        /// <summary>How many months of fees and costs are kept.</summary>
        public const int MonthsKept = 120;

        public ActorId Owner { get; internal set; }

        /// <summary>The business itself, which holds the account at the bank.</summary>
        public ActorId Actor { get; internal set; }
        public AccountId Till { get; internal set; }
        public string Name { get; internal set; } = "";
        public GameDate Since { get; internal set; }

        /// <summary>All fees and all costs so far.</summary>
        public Money Fees { get; internal set; }
        public Money Costs { get; internal set; }

        /// <summary>The same for each month, in cents, newest last.</summary>
        public List<long> MonthlyFees { get; } = new List<long>();
        public List<long> MonthlyCosts { get; } = new List<long>();

        internal static AssetManager Sync(StateSync s, AssetManager manager)
        {
            manager ??= new AssetManager();
            manager.Owner = new ActorId(s.Value("owner", manager.Owner.Value));
            manager.Actor = new ActorId(s.Value("actor", manager.Actor.Value));
            manager.Till = new AccountId(s.Value("till", manager.Till.Value));
            manager.Name = s.Value("name", manager.Name);
            manager.Since = s.Value("since", manager.Since);
            manager.Fees = s.Value("fees", manager.Fees);
            manager.Costs = s.Value("costs", manager.Costs);
            s.Packed("monthly_fees", manager.MonthlyFees);
            s.Packed("monthly_costs", manager.MonthlyCosts);
            return manager;
        }
    }
}
