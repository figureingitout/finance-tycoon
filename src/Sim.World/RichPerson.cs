using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    /// <summary>A family's part of one listed company. The shares are among those that everyone else holds.</summary>
    public sealed class FamilyStake
    {
        public int Listing;
        public long Shares;

        internal static FamilyStake Sync(StateSync s, FamilyStake stake)
        {
            stake ??= new FamilyStake();
            stake.Listing = s.Value("listing", stake.Listing);
            stake.Shares = s.Value("shares", stake.Shares);
            return stake;
        }
    }

    /// <summary>One of the richest people in the world.</summary>
    public sealed class RichPerson
    {
        /// <summary>Never used twice in a run.</summary>
        public int Number { get; internal set; }
        public string FirstName { get; internal set; } = "";
        public string LastName { get; internal set; } = "";
        public string Name => FirstName + " " + LastName;
        public GameDate Birthday { get; internal set; }

        /// <summary>Where the money came from, such as "Hotels" or the name of a company.</summary>
        public string Source { get; internal set; } = "";
        public List<FamilyStake> Stakes { get; } = new List<FamilyStake>();

        /// <summary>Everything that is not in shares: private businesses, property, bonds and cash.</summary>
        public Money Other { get; internal set; }

        /// <summary>What the fortune was on the first of the month.</summary>
        public Money MonthStart { get; internal set; }

        public int AgeOn(GameDate today)
        {
            int years = today.Year - Birthday.Year;
            return today.Month < Birthday.Month || (today.Month == Birthday.Month && today.Day < Birthday.Day) ? years - 1 : years;
        }

        internal static RichPerson Sync(StateSync s, RichPerson person)
        {
            person ??= new RichPerson();
            person.Number = s.Value("number", person.Number);
            person.FirstName = s.Value("first_name", person.FirstName);
            person.LastName = s.Value("last_name", person.LastName);
            person.Birthday = s.Value("birthday", person.Birthday);
            person.Source = s.Value("source", person.Source);
            person.Other = s.Value("other", person.Other);
            person.MonthStart = s.Value("month_start", person.MonthStart);
            s.List("stakes", person.Stakes, FamilyStake.Sync);
            return person;
        }
    }

    /// <summary>One line of the rich list.</summary>
    public readonly struct RichPlace
    {
        public readonly RichPerson Person;
        public readonly Money Worth;

        public RichPlace(RichPerson person, Money worth)
        {
            Person = person;
            Worth = worth;
        }
    }
}
