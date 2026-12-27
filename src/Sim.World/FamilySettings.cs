using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;

namespace Tycoon.Sim.World
{
    /// <summary>Something nice to do together, or a kind of wedding.</summary>
    public sealed class FamilyEvent
    {
        public string Id = "";
        public string Name = "";

        /// <summary>In the prices of the first year, like every amount here.</summary>
        public Money Cost;

        /// <summary>Points of closeness it adds.</summary>
        public int Closeness;
    }

    /// <summary>A school, or what comes after it.</summary>
    public sealed class SchoolInfo
    {
        public string Id = "";
        public string Name = "";
        public string About = "";
        public Money Monthly;

        /// <summary>For colleges: how long it takes. Zero means going to work instead.</summary>
        public int Months;

        /// <summary>Points for a beginner: in a year at a school, or over all of a college.</summary>
        public SkillSet Teaches;
    }

    /// <summary>A rate or an amount from an age or an amount on.</summary>
    public readonly struct AgeStep
    {
        public readonly int Age;
        public readonly Fix Yearly;

        public AgeStep(int age, Fix yearly)
        {
            Age = age;
            Yearly = yearly;
        }
    }

    public readonly struct AgeCost
    {
        public readonly int FromAge;
        public readonly Money Monthly;

        public AgeCost(int fromAge, Money monthly)
        {
            FromAge = fromAge;
            Monthly = monthly;
        }
    }

    public readonly struct CostStep
    {
        public readonly Money From;
        public readonly Fix Rate;

        public CostStep(Money from, Fix rate)
        {
            From = from;
            Rate = rate;
        }
    }

    public readonly struct HomeSize
    {
        public readonly string Home;
        public readonly int Fits;

        public HomeSize(string home, int fits)
        {
            Home = home;
            Fits = fits;
        }
    }

    public readonly struct TrustPart
    {
        public readonly string Fund;
        public readonly Fix Share;

        public TrustPart(string fund, Fix share)
        {
            Fund = fund;
            Share = share;
        }
    }

    /// <summary>What a trustee keeps a trust's money in. Whatever the parts leave stays cash.</summary>
    public sealed class TrustPlan
    {
        public string Id = "";
        public string Name = "";
        public string About = "";
        public List<TrustPart> Parts { get; } = new List<TrustPart>();
    }

    /// <summary>Partners, children, growing old and passing on, from an era pack.</summary>
    public sealed class FamilySettings
    {
        public List<string> MenNames { get; } = new List<string>();
        public List<string> WomenNames { get; } = new List<string>();
        public List<string> NamesOf(Gender gender) => gender == Gender.Man ? MenNames : WomenNames;
        public Gender GenderOf(string name) => MenNames.Contains(name) ? Gender.Man : WomenNames.Contains(name) ? Gender.Woman : Gender.Unknown;
        public static Gender Other(Gender gender) => gender == Gender.Man ? Gender.Woman : gender == Gender.Woman ? Gender.Man : Gender.Unknown;
        public List<string> Likes { get; } = new List<string>();
        public List<FamilyEvent> Outings { get; } = new List<FamilyEvent>();
        public List<FamilyEvent> Weddings { get; } = new List<FamilyEvent>();
        public List<HomeSize> Homes { get; } = new List<HomeSize>();
        public int OwnHomeFits;

        /// <summary>The part of a partner's pay that reaches the household after tax and their own spending.</summary>
        public Fix PartnerShares;
        public Money BirthCost;
        public int BirthDays;
        public Money AdoptionCost;
        public int AdoptionDays;

        /// <summary>What the government pays a year for each child under 17.</summary>
        public Money ChildCredit;
        public List<AgeCost> ChildCosts { get; } = new List<AgeCost>();
        public List<SchoolInfo> Schools { get; } = new List<SchoolInfo>();

        /// <summary>The first one is going to work.</summary>
        public List<SchoolInfo> Colleges { get; } = new List<SchoolInfo>();
        public string CollegeCredential = "";

        /// <summary>The chance to die within a year, from each age on. Nobody younger than the first dies.</summary>
        public List<AgeStep> ChanceToDie { get; } = new List<AgeStep>();
        public Money LivingTrustCost;
        public Money FamilyTrustCost;
        public List<CostStep> CourtCosts { get; } = new List<CostStep>();
        public List<TrustPlan> TrustPlans { get; } = new List<TrustPlan>();

        public FamilyEvent? FindOuting(string id) => Outings.Find(item => item.Id == id);
        public FamilyEvent? FindWedding(string id) => Weddings.Find(item => item.Id == id);
        public SchoolInfo? FindSchool(string id) => Schools.Find(item => item.Id == id);
        public SchoolInfo? FindCollege(string id) => Colleges.Find(item => item.Id == id);
        public TrustPlan? FindPlan(string id) => TrustPlans.Find(item => item.Id == id);
    }
}
