using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    /// <summary>A finished step of a giant project.</summary>
    public sealed class GiantPart
    {
        public int Plan { get; internal set; }
        public GameDate Opened { get; internal set; }

        /// <summary>All that it cost, with the trouble on the way.</summary>
        public Money Paid { get; internal set; }

        /// <summary>The usual price for its size in the prices of the first year. What it is worth follows from it.</summary>
        public Money Price { get; internal set; }

        internal static GiantPart Sync(StateSync s, GiantPart part)
        {
            part ??= new GiantPart();
            part.Plan = s.Value("plan", part.Plan);
            part.Opened = s.Value("opened", part.Opened);
            part.Paid = s.Value("paid", part.Paid);
            part.Price = s.Value("price", part.Price);
            return part;
        }
    }

    /// <summary>Another team of the league. It is called after its city.</summary>
    public sealed class LeagueTeam
    {
        public int City { get; internal set; }
        public Fix Strength { get; internal set; }
        public int Wins { get; internal set; }
        public int Ties { get; internal set; }

        internal static LeagueTeam Sync(StateSync s, LeagueTeam team)
        {
            team ??= new LeagueTeam();
            team.City = s.Value("city", team.City);
            team.Strength = s.Value("strength", team.Strength);
            team.Wins = s.Value("wins", team.Wins);
            team.Ties = s.Value("ties", team.Ties);
            return team;
        }
    }

    /// <summary>One season that is over.</summary>
    public sealed class SeasonResult
    {
        public int Year { get; internal set; }
        public int Wins { get; internal set; }
        public int Losses { get; internal set; }
        public int Place { get; internal set; }

        /// <summary>How many rounds after the season were won. All of them is the title.</summary>
        public int Rounds { get; internal set; }
        public bool Title { get; internal set; }

        internal static SeasonResult Sync(StateSync s, SeasonResult season)
        {
            season ??= new SeasonResult();
            season.Year = s.Value("year", season.Year);
            season.Wins = s.Value("wins", season.Wins);
            season.Losses = s.Value("losses", season.Losses);
            season.Place = s.Value("place", season.Place);
            season.Rounds = s.Value("rounds", season.Rounds);
            season.Title = s.Value("title", season.Title);
            return season;
        }
    }

    /// <summary>A whole block of a city on which a stadium stands or goes up. It was a park before.</summary>
    public sealed class StadiumGround
    {
        /// <summary>The number of the project, or 0 once it was sold. The building stays.</summary>
        public int Giant { get; internal set; }
        public string Name { get; internal set; } = "";
        public string Sport { get; internal set; } = "";
        public int Neighborhood { get; internal set; }
        public int Block { get; internal set; }
        public bool IsOpen { get; internal set; }

        internal static StadiumGround Sync(StateSync s, StadiumGround ground)
        {
            ground ??= new StadiumGround();
            ground.Giant = s.Value("giant", ground.Giant);
            ground.Name = s.Value("name", ground.Name);
            ground.Sport = s.Value("sport", ground.Sport);
            ground.Neighborhood = s.Value("neighborhood", ground.Neighborhood);
            ground.Block = s.Value("block", ground.Block);
            ground.IsOpen = s.Value("open", ground.IsOpen);
            return ground;
        }
    }

    public sealed class TeamState
    {
        public string Sport { get; internal set; } = "";

        /// <summary>The places of its two colors in the list that screens show.</summary>
        public int Color { get; internal set; }
        public int SecondColor { get; internal set; }

        /// <summary>Levels from 0 up. See <see cref="LeagueSettings"/>.</summary>
        public int Pay { get; internal set; } = 1;
        public int Tickets { get; internal set; } = 1;

        /// <summary>From 0 to 100. An ordinary team has 50 of each.</summary>
        public Fix Strength { get; internal set; }
        public Fix Fans { get; internal set; }

        /// <summary>Weeks of this season played, or -1 between seasons.</summary>
        public int Week { get; internal set; } = -1;
        public int Wins { get; internal set; }
        public int Losses { get; internal set; }
        public int Ties { get; internal set; }

        /// <summary>The round after the season that comes next, from 1, or 0.</summary>
        public int Round { get; internal set; }
        public int Place { get; internal set; }
        public int SeasonYear { get; internal set; }
        public int Titles { get; internal set; }

        /// <summary>The last result in words, such as "Won 2 of 3".</summary>
        public string Last { get; internal set; } = "";
        public List<LeagueTeam> Others { get; } = new List<LeagueTeam>();

        /// <summary>Who is still in it after the season, by their place in the list of others, and -1 for this team.</summary>
        public List<long> Left { get; } = new List<long>();
        public List<SeasonResult> Seasons { get; } = new List<SeasonResult>();

        internal void Sync(StateSync s)
        {
            Sport = s.Value("sport", Sport);
            Color = s.Value("color", Color);
            SecondColor = s.Value("second_color", SecondColor);
            Pay = s.Value("pay", Pay);
            Tickets = s.Value("tickets", Tickets);
            Strength = s.Value("strength", Strength);
            Fans = s.Value("fans", Fans);
            Week = s.Value("week", Week);
            Wins = s.Value("wins", Wins);
            Losses = s.Value("losses", Losses);
            Ties = s.Value("ties", Ties);
            Round = s.Value("round", Round);
            Place = s.Value("place", Place);
            SeasonYear = s.Value("season_year", SeasonYear);
            Titles = s.Value("titles", Titles);
            Last = s.Value("last", Last);
            s.List("others", Others, LeagueTeam.Sync);
            s.Packed("left", Left);
            s.List("seasons", Seasons, SeasonResult.Sync);
        }
    }

    /// <summary>A project that takes years: its finished steps, and the one being built.</summary>
    public sealed class Giant
    {
        public int Number { get; internal set; }
        public string Kind { get; internal set; } = "";
        public ActorId Owner { get; internal set; }
        public string Name { get; internal set; } = "";

        /// <summary>The city it belongs to, by its ID.</summary>
        public string City { get; internal set; } = "";
        public GameDate Started { get; internal set; }

        /// <summary>The finished steps, in the order of the kind.</summary>
        public List<GiantPart> Parts { get; } = new List<GiantPart>();

        /// <summary>True while the next step is being built, also when the work stands still.</summary>
        public bool IsBuilding { get; internal set; }
        public int Plan { get; internal set; }

        /// <summary>The part of the step that is done, from 0 to 1, and what was paid for it.</summary>
        public Fix Done { get; internal set; }
        public Money Paid { get; internal set; }

        /// <summary>The owner sent the workers home, or there was no money for the month.</summary>
        public bool IsPaused { get; internal set; }
        public bool IsShort { get; internal set; }

        /// <summary>Months in which nothing moves, after trouble.</summary>
        public int Waits { get; internal set; }

        /// <summary>Trouble that waits for the owner's answer, or empty.</summary>
        public string Trouble { get; internal set; } = "";
        public GameDate Since { get; internal set; }

        /// <summary>A risk that was taken: which trouble, which answer, when it shows, and whether it ends badly.</summary>
        public string Risk { get; internal set; } = "";
        public int RiskAnswer { get; internal set; }
        public GameDate RiskEnds { get; internal set; }
        public bool RiskIsBad { get; internal set; }

        /// <summary>Losses that later profits may be set against for tax.</summary>
        public Money Loss { get; internal set; }

        /// <summary>What last month brought after costs, and all months together.</summary>
        public Money LastProfit { get; internal set; }
        public Money Earned { get; internal set; }

        /// <summary>All that was ever paid for building it, and what counts as its price for tax.</summary>
        public Money Spent { get; internal set; }
        public Money Basis { get; internal set; }

        /// <summary>Null for anything but a team.</summary>
        public TeamState? Team { get; internal set; }

        internal static Giant Sync(StateSync s, Giant giant)
        {
            giant ??= new Giant();
            giant.Number = s.Value("number", giant.Number);
            giant.Kind = s.Value("kind", giant.Kind);
            giant.Owner = new ActorId(s.Value("owner", giant.Owner.Value));
            giant.Name = s.Value("name", giant.Name);
            giant.City = s.Value("city", giant.City);
            giant.Started = s.Value("started", giant.Started);
            s.List("parts", giant.Parts, GiantPart.Sync);
            giant.IsBuilding = s.Value("building", giant.IsBuilding);
            giant.Plan = s.Value("plan", giant.Plan);
            giant.Done = s.Value("done", giant.Done);
            giant.Paid = s.Value("paid", giant.Paid);
            giant.IsPaused = s.Value("paused", giant.IsPaused);
            giant.IsShort = s.Value("short", giant.IsShort);
            giant.Waits = s.Value("waits", giant.Waits);
            giant.Trouble = s.Value("trouble", giant.Trouble);
            giant.Since = s.Value("since", giant.Since);
            giant.Risk = s.Value("risk", giant.Risk);
            giant.RiskAnswer = s.Value("risk_answer", giant.RiskAnswer);
            giant.RiskEnds = s.Value("risk_ends", giant.RiskEnds);
            giant.RiskIsBad = s.Value("risk_is_bad", giant.RiskIsBad);
            giant.Loss = s.Value("loss", giant.Loss);
            giant.LastProfit = s.Value("last_profit", giant.LastProfit);
            giant.Earned = s.Value("earned", giant.Earned);
            giant.Spent = s.Value("spent", giant.Spent);
            giant.Basis = s.Value("basis", giant.Basis);
            bool team = s.Value("has_team", giant.Team != null);
            if (team) s.Group("team", (giant.Team ??= new TeamState()).Sync);
            return giant;
        }
    }
}
