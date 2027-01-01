using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>One way to answer.</summary>
    public sealed class ChoiceOptionView
    {
        public string Label = "";
        public string Detail = "";
        public Money Cost;

        /// <summary>True if there is less than that in the bank.</summary>
        public bool TooMuch;
    }

    public sealed class ChoiceView
    {
        public int Number;
        public string Title = "";
        public string Text = "";

        /// <summary>What somebody says, or empty, with who it is.</summary>
        public string Says = "";
        public string Who = "";
        public string Initials = "";
        public GameDate On;

        /// <summary>The last day to decide.</summary>
        public GameDate Until;
        public int DaysLeft;
        public bool IsOpen;

        /// <summary>True if nobody decided.</summary>
        public bool Passed;

        /// <summary>Only for the one that is open.</summary>
        public List<ChoiceOptionView> Options { get; } = new List<ChoiceOptionView>();

        /// <summary>What the player did, and what happened at once. Empty while it is open.</summary>
        public string Picked = "";
        public string Reply = "";
        public GameDate PickedOn;

        /// <summary>True while something may still come of it.</summary>
        public bool IsWaiting;

        /// <summary>How it turned out, or empty.</summary>
        public string End = "";
        public GameDate EndedOn;

        /// <summary>The number of the choice it went on with, or 0.</summary>
        public int Next;
    }

    public sealed class ChoicesView
    {
        /// <summary>False in a world without them.</summary>
        public bool Exist;

        /// <summary>The one that waits for the player, or null.</summary>
        public ChoiceView? Open;

        /// <summary>Those the player answered or let pass, the newest first.</summary>
        public List<ChoiceView> Before { get; } = new List<ChoiceView>();

        public ChoiceView? Find(int number) => Open?.Number == number ? Open : Before.Find(item => item.Number == number);
    }

    /// <summary>Reads what the player had to decide out of a world. Never changes it, and never tells how something will turn out.</summary>
    internal static class ChoiceReader
    {
        public static ChoicesView All(GameWorld world)
        {
            var view = new ChoicesView { Exist = world.HasChoices };
            for (int i = world.Choices.Count - 1; i >= 0; i--)
            {
                Choice choice = world.Choices[i];
                if (choice.IsOpen) view.Open = One(world, choice);
                else view.Before.Add(One(world, choice));
            }
            return view;
        }

        private static ChoiceView One(GameWorld world, Choice choice)
        {
            ChoiceStory story = world.StoryOf(choice);
            GameDate until = choice.On.AddDays(world.Settings.Choices!.DaysToDecide);
            var view = new ChoiceView
            {
                Number = choice.Number, Title = world.TitleOf(choice), Text = world.TextOf(choice), Says = world.SaysOf(choice), Who = WhoOf(story, choice), On = choice.On, Until = until, DaysLeft = (int)(until.DayNumber - world.Today.DayNumber),
                IsOpen = choice.IsOpen, Passed = choice.Picked == Choice.Passed, IsWaiting = choice.IsWaiting, End = world.EndOf(choice), EndedOn = choice.Due, Next = choice.Next, PickedOn = choice.PickedOn,
            };
            view.Initials = RivalReader.Initials(view.Who);
            if (choice.IsOpen)
            {
                Money cash = world.GetAccount(world.PlayerPerson.Cash).Balance;
                for (int i = 0; i < story.Options.Count; i++)
                    view.Options.Add(new ChoiceOptionView { Label = world.Filled(story.Options[i].Label, choice, i), Detail = world.Filled(DetailOf(story.Options[i]), choice, i), Cost = choice.CostOf(i), TooMuch = choice.CostOf(i) > cash });
            }
            else if (choice.Picked >= 0)
            {
                view.Picked = world.Filled(story.Options[choice.Picked].Label, choice, choice.Picked);
                view.Reply = world.Filled(story.Options[choice.Picked].Reply, choice, choice.Picked);
            }
            return view;
        }

        // Nobody should have to look for the price somewhere else.
        private static string DetailOf(ChoiceOption option) => option.Cost == null || (option.Label + option.Detail).Contains("{cost}") ? option.Detail : option.Detail + " It costs {cost}.";

        /// <summary>Whoever speaks: somebody the player knows, or somebody new.</summary>
        private static string WhoOf(ChoiceStory story, Choice choice) =>
            story.About == ChoiceAbout.Rival || story.About >= ChoiceAbout.Partner ? choice.SubjectName : story.Text.Contains("{full}") ? choice.FirstName + " " + choice.LastName : choice.FirstName;
    }
}
