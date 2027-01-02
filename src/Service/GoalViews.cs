using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>What the run was started for, and how far it is.</summary>
    public sealed class GoalView
    {
        public GameMode Mode;

        /// <summary>For runs of a number of years.</summary>
        public int Years;
        public GameDate Started;
        public GameDate Ends;

        /// <summary>For money goals. Zero means first place on the rich list.</summary>
        public Money Target;
        public int HoldDays;

        /// <summary>Days in a row at the goal so far.</summary>
        public int HeldDays;

        /// <summary>From 0 to 1. Always 0 without a goal.</summary>
        public Fix Progress;
        public Money Worth;

        /// <summary>The player's place in the world, or 0 if there is no rich list. Below the list it is an estimate.</summary>
        public long Place;

        /// <summary>What the richest other person has.</summary>
        public Money RichestWorth;
        public string Title = "";

        /// <summary>Empty at the highest title.</summary>
        public string NextTitle = "";
        public Money NextTitleAt;
        public int Earned;
        public int AllAchievements;

        /// <summary>How the run ended. The player may keep playing, but this never changes.</summary>
        public bool IsDone;
        public GameDate DoneOn;
        public Money DoneWorth;
        public long DonePlace;
        public bool ResultSeen;

        /// <summary>True if the last of the family died first. A money goal was then not reached.</summary>
        public bool EndedEarly;

        /// <summary>True once nobody is left to play.</summary>
        public bool IsOver;

        /// <summary>True if people grow old in this run.</summary>
        public bool Aging;

        public Money BestWorth;
        public GameDate BestWorthOn;
        public Fix BestYear;
        public Money BestProfit;
        public Money BestProperty;
        public Fix BestBank;
        public bool OwnerActed;
        public Difficulty Difficulty;

        /// <summary>Null in every other kind of run. It stays after the challenge is over.</summary>
        public ChallengeView? Challenge;
    }

    /// <summary>The challenge of this run, and how far the player is with it.</summary>
    public sealed class ChallengeView
    {
        public string Id = "";
        public string Name = "";
        public ChallengeGoal Goal;
        public List<string> Rules { get; } = new List<string>();

        /// <summary>Days since the run began, up to the end of the challenge.</summary>
        public long Days;
        public int GoldDays;
        public int SilverDays;

        /// <summary>Both are none until it is over. Then one of them is not.</summary>
        public Medal Medal;
        public ChallengeLoss Loss;

        /// <summary>What is closed until the challenge is over, and what the game says about it. Empty if everything is open.</summary>
        public List<PlayArea> Closed { get; } = new List<PlayArea>();
        public string NotAllowed = "";

        /// <summary>The debt it is about: the player's own, or the loan of the business. What it was, and what is left.</summary>
        public Money Began;
        public Money Left;

        /// <summary>For the player's own debt: its number, what is paid each month, and the interest a year. And what else the player owes.</summary>
        public int Debt;
        public Money Payment;
        public Fix Rate;
        public Money Others;

        /// <summary>The business, or 0. Good quarters in a row, and how many it takes.</summary>
        public int Firm;
        public string FirmName = "";
        public Money Bills;
        public int Quarters;
        public int QuartersNeeded;

        /// <summary>What the property is worth after everything that is owed.</summary>
        public Money Property;
    }

    public sealed class RichRow
    {
        public int Place;

        /// <summary>Zero for the player.</summary>
        public int Number;
        public string Name = "";
        public string Source = "";
        public int Age;
        public Money Worth;

        /// <summary>Since the first of this month.</summary>
        public Money Change;
    }

    public sealed class RichListView
    {
        /// <summary>Richest first. Empty in worlds without a rich list.</summary>
        public List<RichRow> Rows { get; } = new List<RichRow>();
        public Money Mine;

        /// <summary>The player's place in the world, which can be far below the list.</summary>
        public long MyPlace;

        /// <summary>What the last person on the list has.</summary>
        public Money Entry;

        /// <summary>The next one above the player, or null in first place.</summary>
        public RichRow? Ahead;
    }

    public sealed class RichStakeView
    {
        public string CompanyId = "";
        public string Company = "";
        public Fix Part;
        public Money Worth;
    }

    public sealed class RichPersonView
    {
        public RichRow Row = new RichRow();
        public List<RichStakeView> Stakes { get; } = new List<RichStakeView>();

        /// <summary>Private wealth: other businesses, property and cash.</summary>
        public Money Other;

        /// <summary>Others on the list from the same family.</summary>
        public List<RichRow> Family { get; } = new List<RichRow>();
    }

    public sealed class AchievementView
    {
        public string Id = "";
        public string Group = "";
        public string Title = "";
        public string Text = "";
        public bool IsEarned;
        public GameDate On;
    }
}
