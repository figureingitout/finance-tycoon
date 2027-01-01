using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;

namespace Tycoon.Sim.World
{
    /// <summary>
    /// A hedge fund that a person started. Everyone in it owns units. A unit is worth a cent on the first day, and later what
    /// the fund has divided by all units, so that money can come and go without changing anybody else's result.
    /// </summary>
    public sealed class OwnFund
    {
        /// <summary>How many months the chart goes back.</summary>
        public const int MonthsKept = 600;

        public ActorId Owner { get; internal set; }

        /// <summary>The fund itself, which holds the account at the broker.</summary>
        public ActorId Actor { get; internal set; }
        public AccountId Account { get; internal set; }
        public string Name { get; internal set; } = "";
        public GameDate Since { get; internal set; }

        /// <summary>All units, and those of the founder.</summary>
        public long Units { get; internal set; }
        public long Mine { get; internal set; }

        /// <summary>What a dollar that was put in on the first day is worth now, and the most it was worth on a New Year's Day.</summary>
        public Fix Dollar { get; internal set; } = Fix.One;
        public Fix Best { get; internal set; } = Fix.One;

        /// <summary>What it was worth on the first of each month, one number after the other as billionths of a dollar.</summary>
        public List<long> Months { get; } = new List<long>();

        public bool TakesClients { get; internal set; } = true;
        public bool IsClosing { get; internal set; }

        /// <summary>What clients want back and did not get yet, and since when.</summary>
        public Money Asked { get; internal set; }
        public GameDate AskedOn { get; internal set; }

        /// <summary>What clients brought and took on the last first of the month.</summary>
        public Money Came { get; internal set; }
        public Money Went { get; internal set; }

        /// <summary>What the founder earned with it, and what its office and staff cost.</summary>
        public Money Fees { get; internal set; }
        public Money Cuts { get; internal set; }
        public Money Costs { get; internal set; }

        internal static OwnFund Sync(StateSync s, OwnFund fund)
        {
            fund ??= new OwnFund();
            fund.Owner = new ActorId(s.Value("owner", fund.Owner.Value));
            fund.Actor = new ActorId(s.Value("actor", fund.Actor.Value));
            fund.Account = new AccountId(s.Value("account", fund.Account.Value));
            fund.Name = s.Value("name", fund.Name);
            fund.Since = s.Value("since", fund.Since);
            fund.Units = s.Value("units", fund.Units);
            fund.Mine = s.Value("mine", fund.Mine);
            fund.Dollar = s.Value("dollar", fund.Dollar);
            fund.Best = s.Value("best", fund.Best);
            s.Packed("months", fund.Months);
            fund.TakesClients = s.Value("takes_clients", fund.TakesClients);
            fund.IsClosing = s.Value("closing", fund.IsClosing);
            fund.Asked = s.Value("asked", fund.Asked);
            fund.AskedOn = s.Value("asked_on", fund.AskedOn);
            fund.Came = s.Value("came", fund.Came);
            fund.Went = s.Value("went", fund.Went);
            fund.Fees = s.Value("fees", fund.Fees);
            fund.Cuts = s.Value("cuts", fund.Cuts);
            fund.Costs = s.Value("costs", fund.Costs);
            return fund;
        }
    }
}
