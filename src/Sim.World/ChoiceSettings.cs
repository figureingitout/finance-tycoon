using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    /// <summary>Whom or what a choice is about. The player needs one of these for it to come up.</summary>
    public enum ChoiceAbout
    {
        Nobody = 0,
        Firm = 1,
        Building = 2,

        /// <summary>A building with at least one tenant in it.</summary>
        LetBuilding = 3,
        Rival = 4,
        Partner = 5,

        /// <summary>A child old enough to have plans, but not to leave.</summary>
        SchoolChild = 6,
        GrownChild = 7,
    }

    /// <summary>An amount that grows with what the player has, within limits that rise with prices.</summary>
    public sealed class ChoiceSum
    {
        public Fix Share;
        public Money Least;
        public Money Most;
    }

    /// <summary>Everything a choice can change besides money.</summary>
    public struct ChoiceEffects
    {
        /// <summary>Points from 0 to 100.</summary>
        public int Finance, Negotiation, Management, Reputation, Energy;

        /// <summary>For the relative it is about, in points from 0 to 100.</summary>
        public int Closeness;

        /// <summary>For the business it is about, where 1 is what people usually think.</summary>
        public Fix FirmReputation, Morale;

        /// <summary>For the building it is about, where 1 is as good as new.</summary>
        public Fix Condition;

        /// <summary>For the rival it is about, from -100 to 100.</summary>
        public int Rival;
    }

    /// <summary>One way a choice can turn out.</summary>
    public sealed class ChoiceEnd
    {
        public Fix Chance;
        public int DaysFrom;
        public int DaysTo;
        public string Text = "";

        /// <summary>How many times what was put in comes back.</summary>
        public Fix Back;
        public ChoiceSum? Gain;
        public ChoiceSum? Bill;
        public ChoiceEffects Effects;

        /// <summary>The story it goes on with, or empty. What was put in then stays in.</summary>
        public string Then = "";
    }

    public sealed class ChoiceOption
    {
        public string Label = "";
        public string Detail = "";

        /// <summary>What happens at once.</summary>
        public string Reply = "";
        public ChoiceSum? Cost;
        public ChoiceSum? Gain;
        public ChoiceEffects Effects;

        /// <summary>Empty if nothing more comes of it.</summary>
        public List<ChoiceEnd> Ends { get; } = new List<ChoiceEnd>();
    }

    /// <summary>Something that happens to the player, with two or three ways to answer it.</summary>
    public sealed class ChoiceStory
    {
        public string Id = "";
        public string Title = "";
        public string Text = "";

        /// <summary>What somebody says, or empty.</summary>
        public string Says = "";

        /// <summary>True for a story that only another one leads to.</summary>
        public bool OnlyLater;
        public Money WorthFrom;
        public int AgeFrom;
        public bool NeedsJob;
        public ChoiceAbout About;
        public List<ChoiceOption> Options { get; } = new List<ChoiceOption>();
    }

    /// <summary>The choices of an era, from its pack.</summary>
    public sealed class ChoicesSettings
    {
        public int FirstFrom, FirstTo;

        /// <summary>Days from one choice to the next.</summary>
        public int BetweenFrom, BetweenTo;
        public int DaysToDecide;

        /// <summary>A story comes up again after so many years at the earliest, with somebody else.</summary>
        public int AgainAfterYears;
        public List<ChoiceStory> Stories { get; } = new List<ChoiceStory>();

        public ChoiceStory? Find(string id) => Stories.Find(story => story.Id == id);
    }
}
