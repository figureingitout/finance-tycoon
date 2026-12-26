using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Banks
{
    public enum LoanKind
    {
        Mortgage = 0,
        Personal = 1,
        Business = 2,

        /// <summary>Loans to people who invest with borrowed money.</summary>
        Margin = 3,
    }

    /// <summary>What one kind of loan brings and costs in normal times.</summary>
    public sealed class LoanTerms
    {
        public LoanKind Kind;
        public string Name = "";
        public string About = "";

        /// <summary>For each band of credit score, from the weakest: what is added to the rate that the loan follows, and the part that is lost in a normal year.</summary>
        public List<Fix> Spreads { get; } = new List<Fix>();
        public List<Fix> Losses { get; } = new List<Fix>();

        /// <summary>How much of it counts when capital is measured.</summary>
        public Fix Weight;

        /// <summary>How many months a loan lasts on average.</summary>
        public int Months;

        /// <summary>What it costs to look after the loans for a year, and what a borrower pays once for a new one, both as a part of the loan.</summary>
        public Fix Care;
        public Fix Fee;

        /// <summary>How much faster people default for each point of unemployment above normal.</summary>
        public int Cyclicality;

        /// <summary>The most that people near the branches want, as a part of the deposits that the branches could have.</summary>
        public Fix Demand;

        /// <summary>True if the rate stays the same for the whole loan. Otherwise it follows the base rate.</summary>
        public bool IsFixed;

        /// <summary>True if a new loan is priced from the ten-year government bond instead of the base rate.</summary>
        public bool IsLong;
    }

    /// <summary>A size of bank: what the Central Bank asks before one may open, and what a branch can do. Dollar amounts are in the prices of the era's first year.</summary>
    public sealed class BankSize
    {
        public string Id = "";
        public string Name = "";
        public string About = "";
        public Money Capital;
        public Money Fee;
        public int ReviewDays;

        /// <summary>The head office, the systems and the first staff.</summary>
        public Money Setup;
        public Money HeadOffice;
        public Money BranchPrice;
        public Money BranchCost;

        /// <summary>What people near one branch would keep there.</summary>
        public Money BranchDeposits;
        public int MostBranches;

        /// <summary>True if it may only have branches in one region.</summary>
        public bool OneRegion;

        /// <summary>The part of its deposits that is above the insured limit.</summary>
        public Fix Uninsured;

        /// <summary>How many of them the game keeps going by itself, and the branches they start with.</summary>
        public int Count;
        public int FewestBranches;
        public int MostAtStart;
        public Money ManagerPay;
    }

    /// <summary>A bank whose shares trade on the exchange.</summary>
    public sealed class ListedBank
    {
        public string Company = "";
        public string Name = "";
        public string Size = "";
        public int Branches;
    }

    public sealed class BanksSettings
    {
        /// <summary>One for each <see cref="LoanKind"/>, in order.</summary>
        public List<LoanTerms> Loans { get; } = new List<LoanTerms>();

        /// <summary>From the smallest.</summary>
        public List<BankSize> Sizes { get; } = new List<BankSize>();
        public List<ListedBank> Listed { get; } = new List<ListedBank>();

        /// <summary>The rules that the Central Bank starts with.</summary>
        public Fix LowestCapital, Buffer, Reserves;
        public Money InsuredLimit;
        public Fix OwnerWeight;

        /// <summary>What insurance costs a sound bank for a year, as a part of its insured deposits.</summary>
        public Fix Premium;

        /// <summary>Added to the base rate at the emergency window.</summary>
        public Fix WindowSpread;

        /// <summary>The part of the base rate that ordinary depositors get.</summary>
        public Fix DepositShare;

        /// <summary>All deposits in the country, as a part of a year's output.</summary>
        public Fix Market;

        /// <summary>The parts from which names are made, the regions with their part of the people, and people who run banks.</summary>
        public List<string> Fronts { get; } = new List<string>();
        public List<string> Backs { get; } = new List<string>();
        public List<string> Regions { get; } = new List<string>();
        public List<string> RegionIds { get; } = new List<string>();
        public List<Fix> RegionShares { get; } = new List<Fix>();
        public List<string> People { get; } = new List<string>();

        public BankSize? FindSize(string id) => Sizes.Find(size => size.Id == id);
        public int PlaceOf(BankSize size) => Sizes.IndexOf(size);
        public LoanTerms Of(LoanKind kind) => Loans[(int)kind];
    }
}
