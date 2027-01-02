using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    /// <summary>A material that a giant project buys on the same market as everybody else.</summary>
    public sealed class GiantMaterial
    {
        /// <summary>The place of the good in the list of goods.</summary>
        public int Good;

        /// <summary>The part of the price that it is in normal times.</summary>
        public Fix Share;
    }

    /// <summary>One way to do a step: small or large, careful or fast, homes or offices.</summary>
    public sealed class GiantPlan
    {
        public string Id = "";
        public string Name = "";
        public string About = "";

        /// <summary>Compared with the usual price, months, earnings and chance of trouble of the step.</summary>
        public Fix Price = Fix.One, Months = Fix.One, Earns = Fix.One, Trouble = Fix.One;

        /// <summary>How large everything built later will be, in price and earnings.</summary>
        public Fix Size = Fix.One;
    }

    public sealed class GiantStep
    {
        public string Id = "";
        public string Name = "";
        public string About = "";

        /// <summary>What the owner hears when it is finished.</summary>
        public string Done = "";
        public Money Price;

        /// <summary>None for something that is bought, not built.</summary>
        public int Months;

        /// <summary>What it earns in a usual year once people know it, and what it costs in any year.</summary>
        public Money Earns, Keep;

        /// <summary>The part of the price that a buyer would pay, and how much faster than other prices that grows in a year.</summary>
        public Fix Worth, Growth;

        /// <summary>The chance in each month of work that something goes wrong.</summary>
        public Fix Trouble;

        /// <summary>How strongly its earnings follow good and bad years.</summary>
        public Fix Swing;

        /// <summary>How much better known the owner is for it, and how much better life is with it.</summary>
        public int Fame, Comfort;

        /// <summary>How much energy a week there brings back, or 0 if nobody can spend a week there.</summary>
        public int Rest;

        /// <summary>What a party there costs, or zero, and how much the host's reputation grows.</summary>
        public Money Party;
        public int PartyFame;
        public List<GiantPlan> Plans { get; } = new List<GiantPlan>();
        public List<GiantMaterial> Materials { get; } = new List<GiantMaterial>();
    }

    /// <summary>What can be done about trouble. How it turns out is drawn when the owner decides.</summary>
    public sealed class GiantAnswer
    {
        public string Name = "";
        public string About = "";

        /// <summary>A part of the price of the step that is due at once. For a team, a part of a year of pay for players, and below zero if it brings money.</summary>
        public Fix Cost;

        /// <summary>Months in which nothing moves.</summary>
        public int Months;

        /// <summary>The chance that it ends badly some months later, and the part of the step that has to be done again then.</summary>
        public Fix Risk, Again;
        public int LaterMonths;
        public string Later = "";

        /// <summary>What the owner hears if a risk was taken and all went well.</summary>
        public string Luck = "";

        /// <summary>For a team: how much better or worse it plays, and how the fans take it.</summary>
        public int Strength, Fans;
    }

    public sealed class GiantTrouble
    {
        public string Id = "";
        public string Title = "";
        public string Text = "";

        /// <summary>The steps during which it can happen, or none if it happens while a team plays.</summary>
        public List<string> Steps { get; } = new List<string>();

        /// <summary>The last one costs nothing and makes nobody wait for money, so there is always an answer.</summary>
        public List<GiantAnswer> Answers { get; } = new List<GiantAnswer>();
    }

    public sealed class GiantKind
    {
        public string Id = "";
        public string Name = "";

        /// <summary>In a sentence: an island, a space company.</summary>
        public string Noun = "";
        public string About = "";

        /// <summary>A name to begin with. The owner can type any other.</summary>
        public string FirstName = "";

        /// <summary>True if it can only be off a city at the sea.</summary>
        public bool NeedsSea;
        public bool IsTeam;
        public Fix SellingFee;
        public List<GiantStep> Steps { get; } = new List<GiantStep>();
        public List<GiantTrouble> Troubles { get; } = new List<GiantTrouble>();
        public GiantTrouble? FindTrouble(string id) => Troubles.Find(trouble => trouble.Id == id);
    }

    public sealed class Sport
    {
        public string Id = "";
        public string Name = "";

        /// <summary>The place where it is played, such as "stadium" or "arena".</summary>
        public string Ground = "";

        /// <summary>Money in this sport compared with the smallest one.</summary>
        public Fix Size = Fix.One;
        public int StartMonth, Weeks, Games;
        public bool HasTies;
        public List<string> Names { get; } = new List<string>();
    }

    /// <summary>What a team earns and costs in a usual year of a sport of size one.</summary>
    public sealed class LeagueSettings
    {
        public int Teams;

        /// <summary>How many of them go on after the season. The best one of these wins the title.</summary>
        public int Last;
        public Money Television, Gate, Fans, Payroll, Staff, Title;

        /// <summary>Compared with the usual payroll and ticket, from the lowest to the highest.</summary>
        public List<Fix> PayLevels { get; } = new List<Fix>();

        /// <summary>How well a team plays in the end at each level of pay. An ordinary one has 50.</summary>
        public List<Fix> Strengths { get; } = new List<Fix>();
        public List<Fix> TicketLevels { get; } = new List<Fix>();

        /// <summary>The chance in a month of a season that the owner has to decide something.</summary>
        public Fix Trouble;
        public List<Sport> Sports { get; } = new List<Sport>();
        public Sport? Find(string id) => Sports.Find(sport => sport.Id == id);
    }

    /// <summary>Projects for people who own everything else: an island, a space company, a sports team, a new part of a city.</summary>
    public sealed class GiantsSettings
    {
        /// <summary>How many days the work waits for an answer before the builders take the one that costs nothing.</summary>
        public int AnswerDays;

        /// <summary>The part of what was paid that a buyer gives for something that is not finished.</summary>
        public Fix Unfinished;

        /// <summary>How many months go by until everybody knows something new and it earns all it can.</summary>
        public int GrowsMonths;
        public List<GiantKind> Kinds { get; } = new List<GiantKind>();
        public LeagueSettings League { get; } = new LeagueSettings();
        public GiantKind? Find(string id) => Kinds.Find(kind => kind.Id == id);
    }
}
