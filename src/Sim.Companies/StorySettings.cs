using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Companies
{
    /// <summary>What the end of a story changes for good.</summary>
    public enum StoryEffect
    {
        /// <summary>What people think of the company's long-run future.</summary>
        Outlook = 1,

        /// <summary>How fast its sales grow in the years after.</summary>
        Growth = 2,

        /// <summary>Its sales, at once.</summary>
        Sales = 3,

        /// <summary>Another company buys it, or does not.</summary>
        Deal = 4,
    }

    /// <summary>One kind of story, such as a court case. In every text, {0} is the company and {1} the other one.</summary>
    public sealed class StorySettings
    {
        public string Id = "";
        public string Title = "";

        /// <summary>What people wait for, such as "The judge rules".</summary>
        public string Next = "";

        /// <summary>How often it is picked, compared with the others.</summary>
        public Fix Weight;

        /// <summary>What the first headline does to the price, and how far apart the good and the bad end are. Both for a company of normal risk.</summary>
        public Fix First, Swing;

        /// <summary>How often it ends well.</summary>
        public Fix GoodChance;
        public StoryEffect Effect;

        /// <summary>How many headlines come between the first and the last, and how many days apart they are.</summary>
        public int FewestBeats, MostBeats, FewestDays, MostDays;

        /// <summary>The lines of business it can happen in. Empty for all.</summary>
        public List<Sector> Sectors { get; } = new List<Sector>();

        /// <summary>Only for companies that spend at least this part of their sales on research.</summary>
        public Fix LeastResearch;

        /// <summary>Only for companies that lenders worry about.</summary>
        public bool OnlyWeak;

        /// <summary>Only while a board runs the company, and not a player.</summary>
        public bool NeedsBoard;

        /// <summary>Two companies are in it, and one wins what the other loses.</summary>
        public bool HasRival;

        public List<string> Start = new List<string>(), GoodTalk = new List<string>(), GoodReport = new List<string>(), BadTalk = new List<string>(), BadReport = new List<string>(), GoodEnd = new List<string>(), BadEnd = new List<string>();
    }

    /// <summary>Every kind of story, and how far the news can be trusted.</summary>
    public sealed class StoriesSettings
    {
        /// <summary>How many stories an ordinary company has in a year, and how often somebody wants to buy a small one.</summary>
        public Fix PerYear, TakeoversPerYear;

        /// <summary>How often loose talk points to the right end, and how often other traders think it does.</summary>
        public Fix TalkIsRight, CrowdTrustsTalk;

        /// <summary>The same for what is on paper.</summary>
        public Fix ReportIsRight, CrowdTrustsReport;

        /// <summary>How much more often a story ends well for a company that lenders trust, and how much of that other traders count on.</summary>
        public Fix Strong, CrowdSeesStrong;

        /// <summary>How much more often it ends badly for a company that lenders worry about, and how much of that other traders count on.</summary>
        public Fix Weak, CrowdSeesWeak;

        public List<StorySettings> Stories { get; } = new List<StorySettings>();

        /// <summary>Headlines for a craze that begins or ends.</summary>
        public List<string> CrazeBegins = new List<string>(), CrazeEnds = new List<string>();
    }
}
