using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    /// <summary>What has to be done to win a challenge.</summary>
    public enum ChallengeGoal
    {
        /// <summary>Pay off the debt the run begins with.</summary>
        ClearDebt = 1,

        /// <summary>Make the business the run begins with earn money again, and pay off its loan.</summary>
        TurnAround = 2,

        /// <summary>Own property worth the target after everything that is owed.</summary>
        OwnProperty = 3,
    }

    /// <summary>A part of the game that a challenge can leave open. Everything a player can do belongs to one of these.</summary>
    public enum PlayArea
    {
        /// <summary>Something that no part is named for yet. It is never on a list, so a challenge with a list does not allow it.</summary>
        Other = 0,

        /// <summary>Work, study, everyday life, a bank account and tax.</summary>
        Life = 1,
        Retirement = 2,
        Credit = 3,
        Property = 4,
        Family = 5,
        Trusts = 6,
        Travel = 7,
        Rivals = 8,
        Choices = 9,
        Things = 10,
        Shares = 11,
        Companies = 12,
        Businesses = 13,
        Goods = 14,
        Banks = 15,
        Funds = 16,
        Casinos = 17,
        Giants = 18,
    }

    /// <summary>The business that a run begins with, and the state it was in a year before, when it began to get worse. Shares are of a year's usual sales, and 1 is usual for the rest.</summary>
    public sealed class FailingBusiness
    {
        public string Kind = "";
        public int Sites;
        public Fix Quality;
        public Fix Reputation;
        public Fix Morale;
        public Fix Skill;
        public Fix Price;
        public Fix Staff;
        public Fix Debt;
        public Fix Rate;
        public Fix Cash;
        public int GoodQuarters;
    }

    /// <summary>The debt that a run begins with.</summary>
    public sealed class StartingDebt
    {
        public string Name = "";
        public Money Amount;
        public Fix Rate;

        /// <summary>What is paid each month: a share of a month's income, but at least the least payment.</summary>
        public Fix OfIncome;
        public Money LeastPayment;
    }

    /// <summary>A run with a hard beginning or narrow rules, and one way to win it.</summary>
    public sealed class ChallengeInfo
    {
        public string Id = "";
        public string Name = "";

        /// <summary>One sentence for the list.</summary>
        public string About = "";

        /// <summary>How it begins, what wins it and what ends it, each in a sentence or two.</summary>
        public List<string> Rules { get; } = new List<string>();

        /// <summary>The background from the era pack, and the cash in place of the background's own.</summary>
        public string Start = "";
        public Money Cash;
        public ChallengeGoal Goal;

        /// <summary>For <see cref="ChallengeGoal.OwnProperty"/>.</summary>
        public Money Target;

        /// <summary>Win within this many days for gold or silver. Anyone who wins later gets bronze.</summary>
        public int GoldDays;
        public int SilverDays;

        /// <summary>What the player may do until the challenge is over. Empty means everything.</summary>
        public List<PlayArea> Allowed { get; } = new List<PlayArea>();

        /// <summary>Said when the player tries something that is not allowed.</summary>
        public string NotAllowed = "";
        public StartingDebt? Debt;
        public FailingBusiness? Business;

        public bool Allows(PlayArea area) => Allowed.Count == 0 || Allowed.Contains(area);
    }

    public sealed class ChallengesSettings
    {
        public List<ChallengeInfo> All { get; } = new List<ChallengeInfo>();
        public ChallengeInfo? Find(string id) => All.Find(item => item.Id == id);
    }
}
