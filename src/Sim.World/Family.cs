using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Life;

namespace Tycoon.Sim.World
{
    /// <summary>What somebody is to the person whose family it is.</summary>
    public enum FamilyTie
    {
        /// <summary>Only met so far.</summary>
        None = 0,
        Dating = 1,
        Married = 2,
        Child = 3,

        /// <summary>A grandchild, or a child of one.</summary>
        Grandchild = 4,
        Parent = 5,
        Sibling = 6,
    }

    /// <summary>Somebody in the family. They grow up, work and grow old by themselves.</summary>
    public sealed class Relative
    {
        public int Number { get; internal set; }

        /// <summary>First name only.</summary>
        public string Name { get; internal set; } = "";
        public Gender Gender { get; internal set; }
        public GameDate Birthday { get; internal set; }
        public FamilyTie Tie { get; internal set; }

        /// <summary>The day the tie began: the first evening out, the wedding or the birth.</summary>
        public GameDate Since { get; internal set; }

        /// <summary>For a grandchild, the number of the child it belongs to.</summary>
        public int Parent { get; internal set; }
        public bool Adopted { get; internal set; }

        /// <summary>From 0 to 100.</summary>
        public Fix Closeness { get; internal set; }

        /// <summary>For partners: the hours a week together that they hope for.</summary>
        public int Hours { get; internal set; }
        public string Likes { get; internal set; } = "";
        public SkillSet Skills;

        /// <summary>The school, for children.</summary>
        public string School { get; internal set; } = "";

        /// <summary>What comes after school, chosen ahead.</summary>
        public string College { get; internal set; } = "";
        public int StudyMonths { get; internal set; }
        public string Credential { get; internal set; } = "";

        /// <summary>Empty when out of work.</summary>
        public string Job { get; internal set; } = "";
        public Money YearlyPay { get; internal set; }
        public int MonthsWorked { get; internal set; }
        public Money Savings { get; internal set; }

        /// <summary>For grown children and grandchildren: who they married, or empty.</summary>
        public string PartnerName { get; internal set; } = "";
        public bool IsGone { get; internal set; }
        public GameDate Died { get; internal set; }

        public int AgeOn(GameDate today) => Person.YearsBetween(Birthday, IsGone ? Died : today);

        internal static Relative Sync(StateSync s, Relative r)
        {
            r ??= new Relative();
            r.Number = s.Value("number", r.Number);
            r.Name = s.Value("name", r.Name);
            r.Gender = (Gender)s.Value("gender", (int)r.Gender);
            r.Birthday = s.Value("birthday", r.Birthday);
            r.Tie = (FamilyTie)s.Value("tie", (int)r.Tie);
            r.Since = s.Value("since", r.Since);
            r.Parent = s.Value("parent", r.Parent);
            r.Adopted = s.Value("adopted", r.Adopted);
            r.Closeness = s.Value("closeness", r.Closeness);
            r.Hours = s.Value("hours", r.Hours);
            r.Likes = s.Value("likes", r.Likes);
            r.Skills.Finance = s.Value("finance", r.Skills.Finance);
            r.Skills.Negotiation = s.Value("negotiation", r.Skills.Negotiation);
            r.Skills.Management = s.Value("management", r.Skills.Management);
            r.School = s.Value("school", r.School);
            r.College = s.Value("college", r.College);
            r.StudyMonths = s.Value("study_months", r.StudyMonths);
            r.Credential = s.Value("credential", r.Credential);
            r.Job = s.Value("job", r.Job);
            r.YearlyPay = s.Value("yearly_pay", r.YearlyPay);
            r.MonthsWorked = s.Value("months_worked", r.MonthsWorked);
            r.Savings = s.Value("savings", r.Savings);
            r.PartnerName = s.Value("partner_name", r.PartnerName);
            r.IsGone = s.Value("is_gone", r.IsGone);
            r.Died = s.Value("died", r.Died);
            return r;
        }
    }

    /// <summary>Somebody the player was, in the family's history.</summary>
    public sealed class Ancestor
    {
        public string Name { get; internal set; } = "";
        public GameDate Born { get; internal set; }
        public GameDate Died { get; internal set; }

        /// <summary>What they had on their last day, before tax.</summary>
        public Money Worth { get; internal set; }

        internal static Ancestor Sync(StateSync s, Ancestor a)
        {
            a ??= new Ancestor();
            a.Name = s.Value("name", a.Name);
            a.Born = s.Value("born", a.Born);
            a.Died = s.Value("died", a.Died);
            a.Worth = s.Value("worth", a.Worth);
            return a;
        }
    }

    /// <summary>What an estate comes to, now or on the day its owner died.</summary>
    public sealed class EstateBill
    {
        /// <summary>Everything owned less everything owed.</summary>
        public Money Worth { get; internal set; }
        public Money CourtCosts { get; internal set; }

        /// <summary>What passes on without tax.</summary>
        public Money Exempt { get; internal set; }
        public Money Tax { get; internal set; }

        /// <summary>The part of tax and court costs that is paid off over ten years. Only known once it is settled.</summary>
        public Money Later { get; internal set; }

        /// <summary>Debts that ended with their owner.</summary>
        public Money Cleared { get; internal set; }
        public Money Left => Worth + Cleared - CourtCosts - Tax;

        internal void Sync(StateSync s)
        {
            Worth = s.Value("worth", Worth);
            CourtCosts = s.Value("court_costs", CourtCosts);
            Exempt = s.Value("exempt", Exempt);
            Tax = s.Value("tax", Tax);
            Later = s.Value("later", Later);
            Cleared = s.Value("cleared", Cleared);
        }
    }

    /// <summary>Money given away for good to the family. It has its own accounts and its own tax file, and a trustee who invests it.</summary>
    public sealed class Trust
    {
        public int Number { get; internal set; }
        public string Name { get; internal set; } = "";
        public ActorId Actor { get; internal set; }
        public AccountId Cash { get; internal set; }
        public AccountId TaxSavings { get; internal set; }

        /// <summary>Below zero in a world without a stock market.</summary>
        public AccountId Brokerage { get; internal set; } = new AccountId(-1);
        public string Plan { get; internal set; } = "";

        /// <summary>Which generation set it up. Only later ones can take money out.</summary>
        public int Generation { get; internal set; }
        public Money Given { get; internal set; }

        /// <summary>True if it pays what the children cost.</summary>
        public bool PaysForChildren { get; internal set; }

        /// <summary>Promised to somebody who may take money out, and paid as soon as enough is sold.</summary>
        public Money Promised { get; internal set; }
        public Money TakenOut { get; internal set; }

        internal static Trust Sync(StateSync s, Trust t)
        {
            t ??= new Trust();
            t.Number = s.Value("number", t.Number);
            t.Name = s.Value("name", t.Name);
            t.Actor = new ActorId(s.Value("actor", t.Actor.Value));
            t.Cash = new AccountId(s.Value("cash", t.Cash.Value));
            t.TaxSavings = new AccountId(s.Value("tax_savings", t.TaxSavings.Value));
            t.Brokerage = new AccountId(s.Value("brokerage", t.Brokerage.Value));
            t.Plan = s.Value("plan", t.Plan);
            t.Generation = s.Value("generation", t.Generation);
            t.Given = s.Value("given", t.Given);
            t.PaysForChildren = s.Value("pays_for_children", t.PaysForChildren);
            t.Promised = s.Value("promised", t.Promised);
            t.TakenOut = s.Value("taken_out", t.TakenOut);
            return t;
        }
    }

    /// <summary>One person's family, from the first evening out to the generations after them.</summary>
    public sealed class Family
    {
        public const int LongestName = 16;
        public const int MostChildren = 8;
        internal const int MostRelatives = 60;

        public ActorId Actor { get; internal set; }

        /// <summary>The family's name, or empty for a player who uses one name only.</summary>
        public string LastName { get; internal set; } = "";

        /// <summary>Of the person who is played now.</summary>
        public Gender Gender { get; internal set; }

        /// <summary>1 for whoever began the run.</summary>
        public int Generation { get; internal set; } = 1;

        /// <summary>Everybody, also those who died while this person was alive.</summary>
        public List<Relative> Relatives { get; } = new List<Relative>();

        /// <summary>People the person could ask out this month.</summary>
        public List<Relative> Candidates { get; } = new List<Relative>();
        public List<Ancestor> Ancestors { get; } = new List<Ancestor>();
        public List<Trust> Trusts { get; } = new List<Trust>();

        /// <summary>True while a child is on the way.</summary>
        public bool IsExpecting { get; internal set; }
        public bool ExpectsAdopted { get; internal set; }
        public GameDate ArrivesOn { get; internal set; }
        /// <summary>The names in mind for a boy and for a girl, or empty.</summary>
        public string ExpectedBoy { get; internal set; } = "";
        public string ExpectedGirl { get; internal set; } = "";
        public GameDate LastOuting { get; internal set; }

        /// <summary>Months in a row in which somebody they date hardly saw them.</summary>
        internal int ColdMonths { get; set; }

        /// <summary>The child who takes over if nobody chooses, or zero for the oldest.</summary>
        public int Heir { get; internal set; }
        public bool HasLivingTrust { get; internal set; }

        /// <summary>Whoever was ever married passes on twice as much without tax.</summary>
        public bool WasMarried { get; internal set; }

        /// <summary>The part of one estate exemption that gifts have used up. It can be up to 2.</summary>
        public Fix ExemptionUsed { get; internal set; }

        /// <summary>What was given to trusts in <see cref="GiftYear"/>.</summary>
        public Money Gifts { get; internal set; }
        public int GiftYear { get; internal set; }

        /// <summary>True from a death until somebody carries on.</summary>
        public bool IsWaiting { get; internal set; }

        /// <summary>True once the last one died without children.</summary>
        public bool IsOver { get; internal set; }

        /// <summary>The last estate that was settled.</summary>
        public EstateBill Estate { get; } = new EstateBill();
        internal int LastNumber { get; set; }

        public Relative? Partner => Relatives.Find(item => !item.IsGone && (item.Tie == FamilyTie.Married || item.Tie == FamilyTie.Dating));
        public Relative? Find(int number) => Relatives.Find(item => item.Number == number);

        /// <summary>Living children, oldest first.</summary>
        public List<Relative> Children()
        {
            List<Relative> children = Relatives.FindAll(item => item.Tie == FamilyTie.Child && !item.IsGone);
            for (int i = 1; i < children.Count; i++)
                for (int k = i; k > 0 && children[k].Birthday < children[k - 1].Birthday; k--) (children[k], children[k - 1]) = (children[k - 1], children[k]);
            return children;
        }

        internal void Sync(StateSync s)
        {
            Actor = new ActorId(s.Value("actor", Actor.Value));
            LastName = s.Value("last_name", LastName);
            Gender = (Gender)s.Value("gender", (int)Gender);
            Generation = s.Value("generation", Generation);
            s.List("relatives", Relatives, Relative.Sync);
            s.List("candidates", Candidates, Relative.Sync);
            s.List("ancestors", Ancestors, Ancestor.Sync);
            s.List("trusts", Trusts, Trust.Sync);
            IsExpecting = s.Value("is_expecting", IsExpecting);
            ExpectsAdopted = s.Value("expects_adopted", ExpectsAdopted);
            ArrivesOn = s.Value("arrives_on", ArrivesOn);
            ExpectedBoy = s.Value("expected_boy", ExpectedBoy);
            ExpectedGirl = s.Value("expected_girl", ExpectedGirl);
            LastOuting = s.Value("last_outing", LastOuting);
            ColdMonths = s.Value("cold_months", ColdMonths);
            Heir = s.Value("heir", Heir);
            HasLivingTrust = s.Value("has_living_trust", HasLivingTrust);
            WasMarried = s.Value("was_married", WasMarried);
            ExemptionUsed = s.Value("exemption_used", ExemptionUsed);
            Gifts = s.Value("gifts", Gifts);
            GiftYear = s.Value("gift_year", GiftYear);
            IsWaiting = s.Value("is_waiting", IsWaiting);
            IsOver = s.Value("is_over", IsOver);
            s.Group("estate", Estate.Sync);
            LastNumber = s.Value("last_number", LastNumber);
        }
    }
}
