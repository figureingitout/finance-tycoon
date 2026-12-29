using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    public enum OfficeJob
    {
        /// <summary>Bids at auctions and visits owners for the player.</summary>
        DealMaker = 1,

        /// <summary>Lists places that cost less than they are worth, once a month.</summary>
        Scout = 2,

        /// <summary>Looks after buildings for a salary instead of an agent's part of the rent.</summary>
        Manager = 3,
    }

    /// <summary>A person's office in one state, and the people who work there.</summary>
    public sealed class Office
    {
        public const int MostManagers = 200;

        /// <summary>Property managers who fit into rented rooms. An own building holds any number.</summary>
        public const int ManagersInRooms = 5;

        /// <summary>Tenants that one property manager looks after.</summary>
        public const int TenantsEach = 100;
        public const int BestLevel = 3;

        public ActorId Owner;

        /// <summary>Places in the lists of states and cities.</summary>
        public int State;
        public int City;

        /// <summary>The owner's own building, or -1 for rented rooms.</summary>
        public int Lot = -1;
        public GameDate Since;

        public int DealMaker;
        public int Scout;
        public int Managers;

        /// <summary>Managers who were here on the first of the month. They are the ones who save the agents' part of the rent.</summary>
        public int Settled;
        public string DealMakerName = "";
        public string ScoutName = "";

        /// <summary>Costs that wait for rent profits to lower.</summary>
        public Money Unused;
        public Money LastCost;

        public int LevelOf(OfficeJob job) => job == OfficeJob.DealMaker ? DealMaker : job == OfficeJob.Scout ? Scout : Managers;

        /// <summary>What a year of one of them costs in an ordinary city at the start of the game.</summary>
        public static Money YearlyPay(OfficeJob job, int level)
        {
            if (job == OfficeJob.Manager) return Money.FromUnits(68_000);
            bool deals = job == OfficeJob.DealMaker;
            return Money.FromUnits(level <= 1 ? (deals ? 75_000 : 52_000) : level == 2 ? (deals ? 120_000 : 78_000) : deals ? 210_000 : 125_000);
        }

        /// <summary>What a deal maker gets off a price by sitting down with the owner.</summary>
        public static Fix DiscountOf(int level) => level <= 0 ? Fix.Zero : level == 1 ? Fix.Ratio(25, 1_000) : level == 2 ? Fix.Ratio(40, 1_000) : Fix.Ratio(55, 1_000);

        /// <summary>How many places a scout lists, and how close they get to the lowest price an owner would take.</summary>
        public static int FindsOf(int level) => level <= 0 ? 0 : level == 1 ? 4 : level == 2 ? 7 : 12;
        public static Fix GuessOf(int level) => level <= 1 ? Fix.Ratio(3, 100) : level == 2 ? Fix.Ratio(15, 1_000) : Fix.Ratio(3, 1_000);

        internal static Office Sync(StateSync s, Office o)
        {
            o ??= new Office();
            o.Owner = new ActorId(s.Value("owner", o.Owner.Value));
            o.State = s.Value("state", o.State);
            o.City = s.Value("city", o.City);
            o.Lot = s.Value("lot", o.Lot);
            o.Since = s.Value("since", o.Since);
            o.DealMaker = s.Value("deal_maker", o.DealMaker);
            o.Scout = s.Value("scout", o.Scout);
            o.Managers = s.Value("managers", o.Managers);
            o.Settled = s.Value("settled", o.Settled);
            o.DealMakerName = s.Value("deal_maker_name", o.DealMakerName);
            o.ScoutName = s.Value("scout_name", o.ScoutName);
            o.Unused = s.Value("unused", o.Unused);
            o.LastCost = s.Value("last_cost", o.LastCost);
            return o;
        }
    }
}
