using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.Property;

namespace Tycoon.Sim.World
{
    /// <summary>A sports team: its league, its seasons, its fans, and the stadium on the city map.</summary>
    public sealed partial class GameWorld
    {
        /// <summary>How many colors a team can choose from.</summary>
        public const int TeamColors = 12;
        private const int SeasonsKept = 60, LoudYears = 5;
        private static readonly Fix Ordinary = Fix.FromInt(50), Full = Fix.FromInt(100);

        /// <summary>A point of strength more than the other team, as a part of the chance to win a game, and to win a round after the season.</summary>
        private static readonly Fix PerPoint = Fix.Ratio(12, 1_000), PerPointInRound = Fix.Ratio(14, 1_000);
        private static readonly Fix LeastChance = Fix.Ratio(7, 100), TieChance = Fix.Ratio(24, 100), HomeHelp = Fix.Ratio(2, 100);
        private static readonly Fix PlayersMove = Fix.Ratio(8, 100), FansMove = Fix.Ratio(6, 100);

        private readonly List<StadiumGround> _stadiums = new List<StadiumGround>();

        /// <summary>In the order in which they were begun. Those that were sold still stand.</summary>
        public IReadOnlyList<StadiumGround> Stadiums => _stadiums;
        public Sport SportOf(TeamState team) => GiantPack.League.Find(team.Sport)!;

        private bool IsKnown(TeamState team)
        {
            LeagueSettings league = GiantPack.League;
            return league.Find(team.Sport) != null && team.Pay >= 0 && team.Pay < league.PayLevels.Count && team.Tickets >= 0 && team.Tickets < league.TicketLevels.Count
                && team.Others.TrueForAll(other => other.City >= 0 && other.City < Map.Cities.Count) && team.Left.TrueForAll(left => left >= -1 && left < team.Others.Count);
        }

        private static Fix Level(Fix value) => Fix.Clamp(value, Fix.Zero, Full);

        // ---- Ground ----------------------------------------------------------------------------------------

        private bool FreeGround(int city, out int town, out int block) => FreeIn(city, HasCasinos ? Houses() : new List<(int Neighborhood, int Block)>(), true, out town, out block);

        /// <summary>True if a stadium still finds a place in a city.</summary>
        public bool HasGroundIn(int city) => FreeGround(city, out _, out _);

        private bool BreakGround(Giant giant)
        {
            if (!FreeGround(CityOf(giant), out int town, out int block)) return false;
            _stadiums.Add(new StadiumGround { Giant = giant.Number, Name = giant.Name, Sport = giant.Team!.Sport, Neighborhood = town, Block = block });
            return true;
        }

        public StadiumGround? StadiumOf(Giant giant) => _stadiums.Find(ground => ground.Giant == giant.Number);

        private void OpenStadium(Giant giant)
        {
            if (StadiumOf(giant) is StadiumGround ground) ground.IsOpen = true;
        }

        /// <summary>A finished stadium stays when its team is sold. Half a one is taken down, and people get their park back.</summary>
        private void LeaveGround(Giant giant)
        {
            if (!(StadiumOf(giant) is StadiumGround ground)) return;
            if (ground.IsOpen) ground.Giant = 0;
            else _stadiums.Remove(ground);
        }

        // ---- Money -----------------------------------------------------------------------------------------

        private Money Scaled(TeamState team, Money amount) => AtToday(amount) * SportOf(team).Size;

        /// <summary>What the players cost in a year.</summary>
        public Money Payroll(TeamState team) => PayrollAt(team, team.Pay);
        public Money PayrollAt(TeamState team, int level) => Scaled(team, GiantPack.League.Payroll) * GiantPack.League.PayLevels[level];

        /// <summary>The part of the seats that is sold. Dear tickets need more fans.</summary>
        public Fix SeatsSold(TeamState team) => SeatsSoldAt(team, team.Tickets);
        public Fix SeatsSoldAt(TeamState team, int level)
        {
            Fix dear = Fix.Max(Fix.Ratio(1, 10), Fix.Ratio(16, 10) - Fix.Ratio(6, 10) * GiantPack.League.TicketLevels[level]);
            return Fix.Min(Fix.One, team.Fans / Ordinary * Fix.Ratio(9, 10) * dear);
        }

        public bool Plays(Giant giant) => giant.Team != null && giant.Parts.Count == KindOf(giant).Steps.Count;
        public Money TelevisionOf(TeamState team) => Scaled(team, GiantPack.League.Television);
        public Money TicketsOf(TeamState team) => TicketsAt(team, team.Tickets);
        public Money TicketsAt(TeamState team, int level) => Scaled(team, GiantPack.League.Gate) * (SeatsSoldAt(team, level) * GiantPack.League.TicketLevels[level]);
        public Money FanSalesOf(TeamState team) => Scaled(team, GiantPack.League.Fans) * (team.Fans / Ordinary);
        public Money StaffOf(TeamState team) => Scaled(team, GiantPack.League.Staff);

        private Money TeamProfit(Giant giant)
        {
            TeamState team = giant.Team!;
            return !Plays(giant) ? Money.Zero : TelevisionOf(team) + TicketsOf(team) + FanSalesOf(team) - Payroll(team) - StaffOf(team);
        }

        /// <summary>A loved team sells for more.</summary>
        private static Fix FansMatter(TeamState team) => Fix.Ratio(85, 100) + team.Fans * Fix.Ratio(3, 1_000);

        // ---- Seasons ---------------------------------------------------------------------------------------

        private TeamState NewTeam(Sport sport, int city, int color, int second)
        {
            var team = new TeamState { Sport = sport.Id, Color = Math.Max(0, Math.Min(TeamColors - 1, color)), SecondColor = Math.Max(0, Math.Min(TeamColors - 1, second)), Strength = Fix.FromInt(42), Fans = Fix.FromInt(45) };

            // The league is in the largest cities of the country.
            var cities = new List<int>();
            for (int i = 0; i < Map.HomeCities; i++) if (i != city) cities.Add(i);
            cities.Sort((a, b) => Map.Cities[a].Size != Map.Cities[b].Size ? Map.Cities[b].Size.CompareTo(Map.Cities[a].Size) : a.CompareTo(b));
            for (int i = 0; i < Math.Min(GiantPack.League.Teams - 1, cities.Count); i++) team.Others.Add(new LeagueTeam { City = cities[i], Strength = Level(Ordinary + _giantRng!.NextNormal() * Fix.FromInt(9)) });
            return team;
        }

        /// <summary>Points for the table: two for a win and one for a tie.</summary>
        private static int PointsOf(LeagueTeam team) => 2 * team.Wins + team.Ties;
        private static int PointsOf(TeamState team) => 2 * team.Wins + team.Ties;

        private static int PlaceOf(TeamState team)
        {
            int place = 1;
            foreach (LeagueTeam other in team.Others) if (PointsOf(other) > PointsOf(team)) place++;
            return place;
        }

        private Fix ChanceOf(Fix strength, Fix other, Fix perPoint) => Fix.Clamp(Fix.Ratio(1, 2) + (strength - other) * perPoint, LeastChance, Fix.One - LeastChance);

        private void PlayWeek(Giant giant, TeamState team)
        {
            if (!Plays(giant)) return;
            Sport sport = SportOf(team);
            if (team.Round > 0) PlayRound(giant, team, sport);
            else if (team.Week >= 0) PlayGames(giant, team, sport);
            else if (Today.Month == sport.StartMonth && Today.Day <= 7) BeginSeason(giant, team, sport);
        }

        private void BeginSeason(Giant giant, TeamState team, Sport sport)
        {
            team.Week = team.Wins = team.Losses = team.Ties = team.Place = 0;
            team.SeasonYear = Today.Year;
            team.Last = "";
            foreach (LeagueTeam other in team.Others)
            {
                other.Wins = other.Ties = 0;
                other.Strength = Level(Ordinary + (other.Strength - Ordinary) * Fix.Ratio(6, 10) + _giantRng!.NextNormal() * Fix.FromInt(7));
            }
            Tell(giant.Owner, NoticeKind.Info, "The " + sport.Name.ToLowerInvariant() + " season begins for " + giant.Name + ".", NoticeTopic.Giants, default, giant.Number);
        }

        private void PlayGames(Giant giant, TeamState team, Sport sport)
        {
            int games = sport.Games * (team.Week + 1) / sport.Weeks - sport.Games * team.Week / sport.Weeks, won = 0, tied = 0;
            for (int i = 0; i < games; i++)
            {
                LeagueTeam other = team.Others[(int)_giantRng!.NextBelow(team.Others.Count)];
                if (sport.HasTies && _giantRng.Chance(TieChance)) tied++;
                else if (_giantRng.Chance(ChanceOf(team.Strength, other.Strength, PerPoint) + HomeHelp * Fix.Ratio(1, 2))) won++;
            }
            foreach (LeagueTeam other in team.Others)
            {
                for (int i = 0; i < games; i++)
                {
                    if (sport.HasTies && _giantRng!.Chance(TieChance)) other.Ties++;
                    else if (_giantRng!.Chance(ChanceOf(other.Strength, Ordinary, PerPoint))) other.Wins++;
                }
            }
            team.Wins += won;
            team.Ties += tied;
            team.Losses += games - won - tied;
            team.Week++;
            team.Place = PlaceOf(team);
            if (games > 0) team.Last = games == 1 ? (won > 0 ? "Won the last game" : tied > 0 ? "Tied the last game" : "Lost the last game") : "Won " + won + " of the last " + games + " games";
            if (team.Week < sport.Weeks) return;

            // Who goes on: the best of the table, and whoever owns the team goes before others with the same points.
            team.Week = -1;
            var table = new List<int>();
            for (int i = 0; i < team.Others.Count; i++) table.Add(i);
            table.Sort((a, b) => PointsOf(team.Others[a]) != PointsOf(team.Others[b]) ? PointsOf(team.Others[b]).CompareTo(PointsOf(team.Others[a])) : a.CompareTo(b));
            team.Left.Clear();
            bool isIn = team.Place <= GiantPack.League.Last;
            for (int i = 0; team.Left.Count < GiantPack.League.Last && i <= table.Count; i++)
            {
                if (isIn && team.Left.Count == team.Place - 1) team.Left.Add(-1);
                if (i < table.Count && team.Left.Count < GiantPack.League.Last) team.Left.Add(table[i]);
            }
            team.Round = 1;
            string record = team.Wins + " wins and " + team.Losses + " losses" + (sport.HasTies ? " and " + team.Ties + " ties" : "");
            Tell(giant.Owner, NoticeKind.Info, giant.Name + " ended the season with " + record + ", number " + team.Place + " of " + (team.Others.Count + 1) + ". " + (isIn ? "Now the playoffs begin." : "That was not enough for the playoffs."), NoticeTopic.Giants, default, giant.Number);
            if (!isIn) Remember(team, 0, false);
        }

        private void PlayRound(Giant giant, TeamState team, Sport sport)
        {
            bool final = team.Left.Count == 2;
            var next = new List<long>();
            for (int i = 0; i < team.Left.Count / 2; i++)
            {
                int a = (int)team.Left[i], b = (int)team.Left[team.Left.Count - 1 - i];
                bool first = _giantRng!.Chance(ChanceOf(StrengthIn(team, a), StrengthIn(team, b), PerPointInRound) + HomeHelp);
                next.Add(first ? a : b);
                if (a >= 0 && b >= 0) continue;
                string other = Map.Cities[team.Others[a < 0 ? b : a].City].Name, round = final ? "the final" : team.Left.Count == 4 ? "the semifinal" : "round " + team.Round;
                bool won = (a < 0) == first;
                team.Last = (won ? "Won " : "Lost ") + round + " against " + other;
                if (won && !final) Tell(giant.Owner, NoticeKind.Info, giant.Name + " won " + round + " against " + other + ".", NoticeTopic.Giants, default, giant.Number);
                else if (!won) Tell(giant.Owner, NoticeKind.Info, giant.Name + " lost " + round + " against " + other + ". The season is over.", NoticeTopic.Giants, default, giant.Number);
                if (!won) Remember(team, team.Round - 1, false);
            }
            team.Left.Clear();
            team.Left.AddRange(next);
            team.Round++;
            if (next.Count > 1) return;
            team.Round = 0;
            team.Left.Clear();
            if (next[0] >= 0)
            {
                AnnounceRich(Map.Cities[team.Others[(int)next[0]].City].Name + " win the " + sport.Name.ToLowerInvariant() + " title.");
                return;
            }
            team.Titles++;
            Remember(team, RoundsToWin(), true);
            team.Fans = LifeEngine.Grow(team.Fans, Fix.FromInt(20));
            Person owner = _life.PersonOf(giant.Owner);
            owner.Reputation = LifeEngine.Grow(owner.Reputation, Fix.FromInt(8));
            Money prize = Scaled(team, GiantPack.League.Title);
            TeamMoney(giant, owner, prize);
            Tell(giant.Owner, NoticeKind.Income, giant.Name + " won the title! The prize is " + prize + ", and the city celebrates.", NoticeTopic.Giants, prize, giant.Number);
            AnnounceRich(giant.Name + " win the " + sport.Name.ToLowerInvariant() + " title. " + Map.Cities[CityOf(giant)].Name + " celebrates with " + Actors.NameOf(giant.Owner) + ".");
        }

        private int RoundsToWin()
        {
            int rounds = 0;
            for (int left = GiantPack.League.Last; left > 1; left /= 2) rounds++;
            return rounds;
        }

        private static Fix StrengthIn(TeamState team, int number) => number < 0 ? team.Strength : team.Others[number].Strength;

        private static void Remember(TeamState team, int rounds, bool title)
        {
            team.Seasons.Add(new SeasonResult { Year = team.SeasonYear, Wins = team.Wins, Losses = team.Losses, Place = team.Place, Rounds = rounds, Title = title });
            if (team.Seasons.Count > SeasonsKept) team.Seasons.RemoveAt(0);
        }

        /// <summary>Good players follow the pay, and fans follow the wins. Neither comes at once.</summary>
        private void TeamMonth(Giant giant, TeamState team)
        {
            if (!Plays(giant)) return;
            LeagueSettings league = GiantPack.League;
            team.Strength = Level(team.Strength + (league.Strengths[team.Pay] - team.Strength) * PlayersMove + _giantRng!.NextNormal() * Fix.Ratio(12, 10));
            int won = team.Wins, lost = team.Losses, loud = 0;
            Fix wins = won + lost == 0 ? Fix.Ratio(1, 2) : Fix.Ratio(won, won + lost);
            foreach (SeasonResult season in team.Seasons) if (season.Title && Today.Year - season.Year <= LoudYears) loud++;
            Fix wanted = Fix.FromInt(25) + Ordinary * wins + Fix.FromInt(Math.Min(3, loud) * 7) - (league.TicketLevels[team.Tickets] - Fix.One) * Fix.FromInt(15);
            team.Fans = Level(team.Fans + (Level(wanted) - team.Fans) * FansMove);
            if (giant.Trouble.Length == 0 && team.Week > 0 && _giantRng.Chance(league.Trouble)) BeginTrouble(giant, _life.PersonOf(giant.Owner), "");
        }

        private CommandCode Run(Giant giant, RunTeam command, out string message)
        {
            if (giant.Team == null) return Deny("That is not a team.", out message);
            LeagueSettings league = GiantPack.League;
            if (command.Pay < 0 || command.Pay >= league.PayLevels.Count || command.Tickets < 0 || command.Tickets >= league.TicketLevels.Count) return Deny("Choose one of the levels.", out message, CommandCode.OutOfRange);
            giant.Team.Pay = command.Pay;
            giant.Team.Tickets = command.Tickets;
            message = "Saved. Players now cost " + Payroll(giant.Team) + " a year. It takes some months until the team plays like it.";
            return CommandCode.Accepted;
        }
    }
}
