using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    /// <summary>Two events of one group never go on at the same time.</summary>
    public enum EventGroup
    {
        Economy = 1,
        Industry = 2,
        Technology = 3,
        Property = 4,
        Crime = 5,
    }

    /// <summary>Shares that an event moves.</summary>
    public sealed class EventTarget
    {
        /// <summary>A line of business, or null.</summary>
        public Sector? Sector;

        /// <summary>True for the line of business that was picked when the event began. With neither, it is the whole market.</summary>
        public bool Picked;

        /// <summary>How far the event moves them when it happens, and how far apart its two ends are. The swing is below zero for shares that lose when it ends well or lasts.</summary>
        public Fix Hit, Swing;
    }

    /// <summary>How long one stage goes on, and how likely its better or bigger end is.</summary>
    public sealed class EventStageSettings
    {
        public Fix Chance;

        /// <summary>How many headlines come between the first and the last, and how many days apart they are.</summary>
        public int FewestBeats, MostBeats, FewestDays, MostDays;

        /// <summary>What everybody waits for.</summary>
        public string Next = "";

        /// <summary>Hints that point to yes and to no: loose talk, and what is on paper.</summary>
        public List<string> YesTalk = new List<string>(), YesReport = new List<string>(), NoTalk = new List<string>(), NoReport = new List<string>();

        /// <summary>The last headline of the stage.</summary>
        public List<string> Yes = new List<string>(), No = new List<string>();
    }

    /// <summary>One kind of event. In every text, {0} is the line of business or the city, if it has one.</summary>
    public sealed class EventSettings
    {
        public string Id = "";
        public string Title = "";

        /// <summary>How a sentence names it, such as "the bank panic".</summary>
        public string Said = "";
        public EventGroup Group;

        /// <summary>What it can do, one line each, in plain words.</summary>
        public List<string> Effects = new List<string>();

        /// <summary>How often it is picked, compared with the others. Zero for a recession, which has its own odds.</summary>
        public Fix Weight;
        public bool IsRecession;

        /// <summary>True for something that lasts or fades, such as a boom. Anything else ends well or badly.</summary>
        public bool Lasts;

        /// <summary>The first warning, or empty for an event that comes without any.</summary>
        public List<string> Begins = new List<string>();

        /// <summary>Whether it happens at all, or null for an event without warning signs.</summary>
        public EventStageSettings? Signs;

        /// <summary>Whether it ends well.</summary>
        public EventStageSettings Course = new EventStageSettings();

        /// <summary>The headline for an event without warning signs.</summary>
        public List<string> Strikes = new List<string>();
        public List<EventTarget> Targets { get; } = new List<EventTarget>();

        /// <summary>The lines of business it can pick from, or empty.</summary>
        public List<Sector> Sectors { get; } = new List<Sector>();

        /// <summary>True if it happens in one city.</summary>
        public bool InCity;

        /// <summary>How far homes and buildings in the city move in price, how far apart the ends are, and what happens to its jobs over the first months.</summary>
        public Fix CityHit, CitySwing, CityJobs;

        /// <summary>A push on all spending and on costs, as parts.</summary>
        public Fix Spending, Costs;

        /// <summary>People hired, or let go below zero, as a part of everyone who can work.</summary>
        public Fix Hired;

        /// <summary>Customers of private businesses while it goes on: more or fewer, as a part.</summary>
        public Fix Customers;

        /// <summary>How much people worry about banks when it happens, from 0 to 1.</summary>
        public Fix Worry;

        /// <summary>Goods whose makers stand still, by their place in the era's list, in how many regions, for how long, and how many of them.</summary>
        public List<int> Goods { get; } = new List<int>();
        public int GoodsRegions, GoodsDays;
        public Fix GoodsPart;

        /// <summary>What it does to rates, bonds, gold, currencies and goods for an event of normal size, or null.</summary>
        public PullTable? Pulls;

        /// <summary>How many companies are hit directly, and what it costs each as a part of a year's sales.</summary>
        public int FewestVictims, MostVictims;
        public Fix VictimCost;
        public string VictimText = "";
    }

    /// <summary>Every kind of event, and how far the news can be trusted.</summary>
    public sealed class EventsSettings
    {
        /// <summary>How many events begin in a year, besides recessions.</summary>
        public Fix PerYear;

        /// <summary>How often loose talk points to the right end, and how often other traders think it does. The same for what is on paper.</summary>
        public Fix TalkIsRight, CrowdTrustsTalk, ReportIsRight, CrowdTrustsReport;
        public List<EventSettings> Kinds { get; } = new List<EventSettings>();

        public EventSettings? Find(string id) => Kinds.Find(item => item.Id == id);
    }
}
