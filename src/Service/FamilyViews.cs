using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>Somebody in the family, or somebody the player has met.</summary>
    public sealed class RelativeView
    {
        public int Number;
        public string Name = "";
        public Gender Gender;
        public int Age;
        public FamilyTie Tie;

        /// <summary>The first evening out, the wedding, or the day a child joined.</summary>
        public GameDate Since;
        public bool IsGone;
        public GameDate Died;
        public bool Adopted;

        /// <summary>From 0 to 100.</summary>
        public Fix Closeness;

        /// <summary>For partners: the hours a week together that they hope for.</summary>
        public int Hours;
        public string Likes = "";

        /// <summary>What they do now, such as "Accountant" or "At college".</summary>
        public string Doing = "";
        public Money YearlyPay;

        /// <summary>For a married partner: what reaches the household a month.</summary>
        public Money Pays;
        public Fix Finance, Negotiation, Management;

        /// <summary>The odds of a yes, for somebody the player could ask out.</summary>
        public Fix Chance;

        /// <summary>For children: what they cost a month now.</summary>
        public Money LivingCost, SchoolCost;
        public string School = "";
        public string College = "";
        public int StudyMonths;

        /// <summary>For grown children and grandchildren: who they married, or empty.</summary>
        public string PartnerName = "";
        public int Children;

        /// <summary>True for the child who carries on unless the player chooses another.</summary>
        public bool IsHeir;
        public bool IsMinor => Age < Sim.Life.LifeEngine.GrownUp;
    }

    /// <summary>Something to buy for the family, at today's prices.</summary>
    public sealed class FamilyOfferView
    {
        public string Id = "";
        public string Name = "";
        public string About = "";

        /// <summary>Once, or a month for schools and colleges.</summary>
        public Money Cost;

        /// <summary>For evenings out and weddings: points of closeness.</summary>
        public int Closeness;

        /// <summary>For colleges. Zero means going to work.</summary>
        public int Months;
    }

    /// <summary>What an estate comes to.</summary>
    public sealed class EstateBillView
    {
        public Money Worth, CourtCosts, Exempt, Tax, Later, Cleared, Left;
    }

    public sealed class TrustView
    {
        public int Number;
        public string Name = "";
        public Money Worth;
        public Money Given;
        public Money TakenOut;

        /// <summary>Asked for and still to be paid.</summary>
        public Money Promised;
        public string Plan = "";
        public string PlanName = "";
        public bool PaysForChildren;

        /// <summary>True if this generation set it up and can give more.</summary>
        public bool IsMine;

        /// <summary>True if the player may take money out now.</summary>
        public bool MayTake;

        /// <summary>What of its worth is in businesses. The rest is money that the trustee can invest or pay out.</summary>
        public Money InBusinesses;
        public List<FirmQuote> Businesses { get; } = new List<FirmQuote>();
    }

    public sealed class AncestorView
    {
        public string Name = "";
        public GameDate Born;
        public GameDate Died;
        public int Age;
        public Money Worth;
    }

    /// <summary>The player's family, what it needs, and what it would get.</summary>
    public sealed class FamilyView
    {
        /// <summary>False in worlds without families.</summary>
        public bool HasFamilies;

        /// <summary>True if people grow old and die in this run.</summary>
        public bool Aging;
        public string Player = "";

        /// <summary>Unknown in a game saved before the game kept it, until the player says.</summary>
        public Gender Gender;
        public int Age;
        public bool IsMinor;

        /// <summary>1 for whoever began the run.</summary>
        public int Generation = 1;
        public RelativeView? Partner;

        /// <summary>People the player could ask out this month.</summary>
        public List<RelativeView> Candidates { get; } = new List<RelativeView>();

        /// <summary>Living children, oldest first.</summary>
        public List<RelativeView> Children { get; } = new List<RelativeView>();

        /// <summary>Living grandchildren, parents and siblings.</summary>
        public List<RelativeView> Others { get; } = new List<RelativeView>();

        /// <summary>Those who died while this person was alive.</summary>
        public List<RelativeView> Gone { get; } = new List<RelativeView>();
        public bool IsExpecting;
        public bool ExpectsAdopted;
        public GameDate ArrivesOn;

        public int HoursKept, HoursNeeded, FreeHours;

        /// <summary>Where closeness is heading with these hours.</summary>
        public Fix ClosenessAhead;
        public int AtHome, HomeFits;

        /// <summary>What the children cost a month, and whether a trust pays it.</summary>
        public Money MonthlyCosts;
        public bool TrustPays;

        public List<FamilyOfferView> Outings { get; } = new List<FamilyOfferView>();

        /// <summary>The first day for the next outing. Today or earlier means now.</summary>
        public GameDate NextOuting;
        public bool CanGoOut;
        public List<FamilyOfferView> Weddings { get; } = new List<FamilyOfferView>();
        public List<FamilyOfferView> Schools { get; } = new List<FamilyOfferView>();
        public List<FamilyOfferView> Colleges { get; } = new List<FamilyOfferView>();

        /// <summary>Why not now, or empty if it is possible.</summary>
        public string WhyNotMarry = "", WhyNoBaby = "", WhyNoAdoption = "";
        public Money BirthCost, AdoptionCost;

        /// <summary>The chance to die within a year. Zero without aging, and before 65.</summary>
        public Fix ChanceToDie;

        /// <summary>What would happen if the player died today.</summary>
        public EstateBillView Estate = new EstateBillView();

        /// <summary>What happened the last time somebody died. Zero worth before that.</summary>
        public EstateBillView LastEstate = new EstateBillView();
        public Fix EstateRate;
        public bool WasMarried;
        public bool HasLivingTrust;
        public Money LivingTrustCost, FamilyTrustCost;
        public List<TrustView> Trusts { get; } = new List<TrustView>();
        public List<FamilyOfferView> Plans { get; } = new List<FamilyOfferView>();

        /// <summary>What can still be given to trusts this year without using up the estate limit, and what is left of that limit.</summary>
        public Money AllowanceLeft, ExemptionLeft;
        public List<AncestorView> Ancestors { get; } = new List<AncestorView>();

        /// <summary>True from a death until the player picks a child. Time stands still.</summary>
        public bool IsWaiting;

        /// <summary>True once the last one died without children. Time stands still for good.</summary>
        public bool IsOver;

        /// <summary>The gift tax on giving this much to a trust today.</summary>
        public Money GiftTaxOn(Money amount) => Money.Max(Money.Zero, amount - AllowanceLeft - ExemptionLeft) * EstateRate;
    }
}
