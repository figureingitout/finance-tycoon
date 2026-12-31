using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    /// <summary>A choice the player had, what they did, and what came of it.</summary>
    public sealed class Choice
    {
        /// <summary>For <see cref="Picked"/>: not decided yet, and never decided.</summary>
        public const int Open = -1, Passed = -2;

        /// <summary>For <see cref="End"/>: whatever it was about is gone, so nothing more comes of it.</summary>
        public const int Faded = -2;

        /// <summary>Never used twice in a run.</summary>
        public int Number { get; internal set; }
        public string Story { get; internal set; } = "";
        public GameDate On { get; internal set; }

        /// <summary>Whoever it is about, if nobody the player knows.</summary>
        public string FirstName { get; internal set; } = "";
        public string LastName { get; internal set; } = "";

        /// <summary>The number of the business, lot, relative or rival it is about, and its name at the time.</summary>
        public int Subject { get; internal set; } = -1;
        public string SubjectName { get; internal set; } = "";
        public string City { get; internal set; } = "";

        /// <summary>What each way costs or brings at once, below zero for what it brings.</summary>
        public List<long> Costs { get; } = new List<long>();

        /// <summary>What the player has in it.</summary>
        public Money Stake { get; internal set; }
        public int Picked { get; internal set; } = Open;
        public GameDate PickedOn { get; internal set; }

        /// <summary>How it turns out, or -1 if nothing more comes of it. Decided with the choice, and nobody sees it before the day.</summary>
        public int End { get; internal set; } = -1;
        public GameDate Due { get; internal set; }

        /// <summary>What it brought or cost in the end.</summary>
        public Money Amount { get; internal set; }
        public bool IsOver { get; internal set; }

        /// <summary>The number of the choice it went on with, or 0.</summary>
        public int Next { get; internal set; }

        public bool IsOpen => Picked == Open;
        public bool IsWaiting => Picked >= 0 && !IsOver;
        public Money CostOf(int option) => Costs[option] > 0 ? Money.FromCents(Costs[option]) : Money.Zero;
        public Money GainOf(int option) => Costs[option] < 0 ? Money.FromCents(-Costs[option]) : Money.Zero;

        internal static Choice Sync(StateSync s, Choice c)
        {
            c ??= new Choice();
            c.Number = s.Value("number", c.Number);
            c.Story = s.Value("story", c.Story);
            c.On = s.Value("on", c.On);
            c.FirstName = s.Value("first_name", c.FirstName);
            c.LastName = s.Value("last_name", c.LastName);
            c.Subject = s.Value("subject", c.Subject);
            c.SubjectName = s.Value("subject_name", c.SubjectName);
            c.City = s.Value("city", c.City);
            s.Packed("costs", c.Costs);
            c.Stake = s.Value("stake", c.Stake);
            c.Picked = s.Value("picked", c.Picked);
            c.PickedOn = s.Value("picked_on", c.PickedOn);
            c.End = s.Value("end", c.End);
            c.Due = s.Value("due", c.Due);
            c.Amount = s.Value("amount", c.Amount);
            c.IsOver = s.Value("is_over", c.IsOver);
            c.Next = s.Value("next", c.Next);
            return c;
        }
    }

    /// <summary>When a story last came up.</summary>
    public readonly struct ToldChoice
    {
        public readonly string Story;
        public readonly GameDate On;

        public ToldChoice(string story, GameDate on)
        {
            Story = story;
            On = on;
        }

        internal static ToldChoice Sync(StateSync s, ToldChoice t) => new ToldChoice(s.Value("story", t.Story ?? ""), s.Value("on", t.On));
    }

    /// <summary>Picks one way of the choice that is open. It cannot be taken back.</summary>
    public sealed class Decide : Command
    {
        public Decide(int choice, int option)
        {
            Choice = choice;
            Option = option;
        }

        public int Choice { get; private set; }
        public int Option { get; private set; }
        public override string Kind => "decide";

        public override void Sync(StateSync s)
        {
            Choice = s.Value("choice", Choice);
            Option = s.Value("option", Option);
        }
    }
}
