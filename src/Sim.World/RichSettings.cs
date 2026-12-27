using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    /// <summary>How likely a family is to own a big part of a company of a certain size, and how big that part is.</summary>
    public sealed class FamilyPart
    {
        /// <summary>For companies worth at least this much.</summary>
        public Money From;
        public Fix Chance;
        public Fix Least;
        public Fix Most;
    }

    /// <summary>One step of how wealth is spread over the world: how many adults have more than an amount.</summary>
    public readonly struct WealthStep
    {
        public readonly Money Worth;
        public readonly long People;

        public WealthStep(Money worth, long people)
        {
            Worth = worth;
            People = people;
        }
    }

    /// <summary>The richest people in the world and how their fortunes change, from an era pack.</summary>
    public sealed class RichSettings
    {
        /// <summary>How many people the list has.</summary>
        public int Listed;

        /// <summary>Nobody on the list has less than this, because someone else would have taken their place. It grows with the economy.</summary>
        public Money Entry;
        public List<string> FirstNames { get; } = new List<string>();
        public List<string> LastNames { get; } = new List<string>();

        /// <summary>Where fortunes outside the stock market come from.</summary>
        public List<string> Sources { get; } = new List<string>();

        /// <summary>Largest companies first.</summary>
        public List<FamilyPart> Families { get; } = new List<FamilyPart>();

        /// <summary>The same for the founders of companies that join the stock market later. They still own more.</summary>
        public List<FamilyPart> Founders { get; } = new List<FamilyPart>();

        /// <summary>How many families start with a fortune outside the stock market.</summary>
        public int PrivateFamilies;

        /// <summary>The smallest and largest of those at the start.</summary>
        public Money PrivateLeast;
        public Money PrivateMost;

        /// <summary>How much of the size of the stock market's moves their private wealth follows.</summary>
        public Fix FollowsMarket;

        /// <summary>What private wealth earns a year besides that.</summary>
        public Fix PrivateGrowth;

        /// <summary>How far one private fortune moves on its own in an ordinary month.</summary>
        public Fix PrivateSwing;

        /// <summary>The part of their shares families sell each year to own other things too.</summary>
        public Fix SellsPerYear;

        /// <summary>The part of a fortune spent and given away each year.</summary>
        public Fix SpendsPerYear;

        /// <summary>What goes to tax and good causes when someone dies.</summary>
        public Fix EstateTax;

        /// <summary>How likely a new fortune is to appear in a year.</summary>
        public Fix NewcomersPerYear;

        /// <summary>Adults in the world, rich or poor.</summary>
        public long Adults;

        /// <summary>From the poorest step to the richest.</summary>
        public List<WealthStep> Steps { get; } = new List<WealthStep>();
    }
}
