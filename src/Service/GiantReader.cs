using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>One way to do a step, with what it costs at today's prices.</summary>
    public sealed class GiantPlanView
    {
        /// <summary>Its place in the list of the step, which a command needs.</summary>
        public int Number;
        public string Name = "";
        public string About = "";
        public Money Price;
        public int Months;

        /// <summary>The first month, or the whole price if it is bought at once.</summary>
        public Money First;
    }

    public sealed class GiantStepView
    {
        public string Id = "";
        public string Name = "";
        public string About = "";

        /// <summary>The usual price of it today and how long it takes, for a step that nobody has begun.</summary>
        public Money Price;
        public int Months;
        public bool IsDone, IsNow;

        /// <summary>For a finished step: how it was done, when it opened, and what it cost, is worth, takes in and costs to run in a year.</summary>
        public string Plan = "", PlanId = "";
        public GameDate Opened;
        public Money Paid, Worth, Sales, Keep;
        public Money Profit => Sales - Keep;
    }

    public sealed class GiantAnswerView
    {
        public int Number;
        public string Name = "";
        public string About = "";

        /// <summary>What it costs at once, or below zero what it brings.</summary>
        public Money Cost;
        public int Months;

        /// <summary>The chance that it goes wrong later.</summary>
        public Fix Risk;
    }

    /// <summary>One team in the table of the league.</summary>
    public sealed class LeagueLine
    {
        public int Place;
        public string Name = "";
        public int Wins, Losses, Ties;
        public bool IsOwn;
    }

    /// <summary>One way to pay the players, or to price the tickets.</summary>
    public sealed class TeamLevelView
    {
        /// <summary>For players what they cost in a year, for tickets what they bring in a year with the fans of today.</summary>
        public Money Money;

        /// <summary>For players how strong the team gets, from 0 to 100, and for tickets the part of the seats that is sold.</summary>
        public Fix Strength, Seats;
        public bool Chosen;
    }

    public sealed class TeamView
    {
        public string Sport = "";
        public string SportName = "";
        public string Ground = "";
        public int Color, SecondColor;
        public Fix Strength, Fans, Seats;

        /// <summary>True once the stadium stands.</summary>
        public bool Plays;

        /// <summary>Weeks of this season that were played and that it has. -1 between seasons.</summary>
        public int Week, Weeks;
        public int Wins, Losses, Ties, Place, Teams, Titles;
        public bool HasTies;

        /// <summary>The round after the season that comes next, or 0, and how many teams are still in it.</summary>
        public int Round, Left;
        public string Last = "";

        /// <summary>The month in which the next season begins.</summary>
        public int StartMonth;
        public Money Television, Tickets, FanSales, Staff, Payroll;
        public List<TeamLevelView> Pay { get; } = new List<TeamLevelView>();
        public List<TeamLevelView> Prices { get; } = new List<TeamLevelView>();

        /// <summary>The whole league, the best first. Empty before the first season.</summary>
        public List<LeagueLine> Table { get; } = new List<LeagueLine>();

        /// <summary>The newest season first.</summary>
        public List<SeasonResult> Seasons { get; } = new List<SeasonResult>();

        /// <summary>The number of its stadium on the map and where that is, or -1.</summary>
        public int Lot = -1;
        public string Town = "";
    }

    /// <summary>A giant project of the player.</summary>
    public sealed class GiantView
    {
        public int Number;
        public string Kind = "";
        public string KindName = "";
        public string Name = "";
        public int City;
        public string Place = "";
        public GameDate Started;
        public List<GiantStepView> Steps { get; } = new List<GiantStepView>();
        public int Finished;

        // What is being built.
        public bool IsBuilding, IsPaused, IsShort;
        public string PlanName = "";
        public Fix Done;
        public Money Paid, Monthly;
        public int MonthsLeft, Waits;

        /// <summary>The ways to do the next step, or empty if it was begun or nothing is left.</summary>
        public List<GiantPlanView> Plans { get; } = new List<GiantPlanView>();

        /// <summary>Trouble that waits for an answer, or empty, and the last day to give one.</summary>
        public string Trouble = "", TroubleText = "";
        public GameDate AnswerBy;
        public List<GiantAnswerView> Answers { get; } = new List<GiantAnswerView>();

        /// <summary>A risk that was taken and has not shown yet, or empty.</summary>
        public string Risk = "";

        public Money Worth, Sells, Spent, Earned, LastProfit, YearlyProfit;
        public Fix SellingFee;

        /// <summary>The steps where the player can spend a week or give a party, or empty, and what a party costs.</summary>
        public string RestAt = "", PartyAt = "";
        public Money Party;

        /// <summary>How large it was planned, for the map: 1 is usual.</summary>
        public Fix Size;
        public TeamView? Team;
        public bool IsFinished => Finished == Steps.Count;
        public GiantStepView? Now => Finished < Steps.Count ? Steps[Finished] : null;
    }

    /// <summary>A kind of giant project, and the player's own if there is one.</summary>
    public sealed class GiantKindView
    {
        public string Id = "";
        public string Name = "";
        public string About = "";
        public string FirstName = "";
        public bool NeedsSea, IsTeam;

        /// <summary>The usual price of the first step and of all of them together today, and how long they take.</summary>
        public Money First, All;
        public int Months;
        public List<GiantStepView> Steps { get; } = new List<GiantStepView>();
        public GiantView? Mine;
    }

    public sealed class GiantsView
    {
        /// <summary>False in a world without them.</summary>
        public bool Exist;
        public Money Cash;
        public GameDate Today;
        public List<GiantKindView> Kinds { get; } = new List<GiantKindView>();

        /// <summary>All of the player's projects together.</summary>
        public Money Worth, Monthly, YearlyProfit;
        public GameDate NextWeekOff, NextParty;
        public GiantKindView? Find(string kind) => Kinds.Find(item => item.Id == kind);
        public GiantView? Find(int number) => Kinds.Find(item => item.Mine != null && item.Mine.Number == number)?.Mine;
    }

    public sealed class GiantCityView
    {
        public int Index;
        public string Id = "";
        public string Place = "";
        public string About = "";
        public bool Chosen;
    }

    public sealed class SportView
    {
        public string Id = "";
        public string Name = "";
        public string FirstName = "";

        /// <summary>What a place in its league costs, compared with the smallest.</summary>
        public Money Price;
        public bool Chosen;
    }

    /// <summary>What the page for planning a new project needs.</summary>
    public sealed class GiantStartView
    {
        public GiantKindView Kind = new GiantKindView();
        public Money Cash;
        public List<GiantCityView> Cities { get; } = new List<GiantCityView>();
        public List<SportView> Sports { get; } = new List<SportView>();
        public List<GiantPlanView> Plans { get; } = new List<GiantPlanView>();
        public GiantCityView City = new GiantCityView();
        public SportView? Sport;

        /// <summary>Why it cannot begin there, or empty.</summary>
        public string WhyNot = "";
    }

    /// <summary>Reads the giant projects out of a world. Never changes it.</summary>
    internal static class GiantReader
    {
        public static GiantsView All(GameWorld world)
        {
            var view = new GiantsView { Exist = world.HasGiants, Today = world.Today };
            if (!world.HasGiants) return view;
            view.Cash = world.GetAccount(world.PlayerPerson.Cash).Balance;
            view.NextWeekOff = world.NextWeekOff;
            view.NextParty = world.NextParty;
            foreach (GiantKind kind in world.Settings.Giants!.Kinds)
            {
                GiantKindView item = KindOf(world, kind);
                if (item.Mine != null)
                {
                    view.Worth += item.Mine.Worth;
                    view.YearlyProfit += item.Mine.YearlyProfit;
                    if (!item.Mine.IsPaused) view.Monthly += item.Mine.Monthly;
                }
                view.Kinds.Add(item);
            }
            return view;
        }

        /// <summary>The ID and the size of each project in a city, for its map.</summary>
        public static List<GiantView> In(GameWorld world, int city)
        {
            var found = new List<GiantView>();
            if (!world.HasGiants) return found;
            foreach (Giant giant in world.Giants) if (giant.Owner == world.Player && world.CityOf(giant) == city) found.Add(Read(world, giant));
            return found;
        }

        private static GiantKindView KindOf(GameWorld world, GiantKind kind)
        {
            var view = new GiantKindView { Id = kind.Id, Name = kind.Name, About = kind.About, FirstName = kind.FirstName, NeedsSea = kind.NeedsSea, IsTeam = kind.IsTeam };
            foreach (GiantStep step in kind.Steps)
            {
                GiantStepView item = Usual(world, step, Fix.One);
                view.Steps.Add(item);
                view.All += item.Price;
                view.Months += item.Months;
            }
            view.First = view.Steps[0].Price;
            if (world.GiantOf(world.Player, kind.Id) is Giant mine) view.Mine = Read(world, mine);
            return view;
        }

        private static GiantStepView Usual(GameWorld world, GiantStep step, Fix size) => new GiantStepView { Id = step.Id, Name = step.Name, About = step.About, Price = world.UsualPrice(step) * size, Months = step.Months };

        private static GiantPlanView Plan(GiantStep step, int number, Money price)
        {
            GiantPlan plan = step.Plans[number];
            int months = GameWorld.MonthsOf(step, plan);
            return new GiantPlanView { Number = number, Name = plan.Name, About = plan.About, Price = price, Months = months, First = months == 0 ? price : price * Fix.Ratio(1, months) };
        }

        public static GiantView Read(GameWorld world, Giant giant)
        {
            GiantKind kind = world.KindOf(giant);
            int city = world.CityOf(giant);
            var view = new GiantView
            {
                Number = giant.Number, Kind = kind.Id, KindName = kind.Name, Name = giant.Name, City = city, Place = world.HasEstate ? world.Estate.Map.PlaceName(city) : "", Started = giant.Started, Finished = giant.Parts.Count,
                IsBuilding = giant.IsBuilding, IsPaused = giant.IsPaused, IsShort = giant.IsShort, Done = giant.Done, Paid = giant.Paid, Monthly = world.MonthlyPrice(giant), MonthsLeft = world.MonthsLeft(giant), Waits = giant.Waits,
                Worth = world.WorthOf(giant), Sells = world.SalePriceOf(giant), Spent = giant.Spent, Earned = giant.Earned, LastProfit = giant.LastProfit, YearlyProfit = world.YearlyProfit(giant), SellingFee = kind.SellingFee,
                RestAt = world.PlaceFor(giant, false)?.Name ?? "", PartyAt = world.PlaceFor(giant, true)?.Name ?? "", Party = world.PlaceFor(giant, true) is GiantStep place ? world.PartyCost(place) : Money.Zero, Size = world.SizeNow(giant),
            };
            for (int i = 0; i < kind.Steps.Count; i++)
            {
                GiantStep step = kind.Steps[i];
                GiantStepView item = Usual(world, step, view.Size);
                item.IsNow = i == giant.Parts.Count;
                if (i < giant.Parts.Count)
                {
                    GiantPart part = giant.Parts[i];
                    (item.IsDone, item.Plan, item.PlanId, item.Opened, item.Paid) = (true, step.Plans[part.Plan].Name, step.Plans[part.Plan].Id, part.Opened, part.Paid);
                    (item.Worth, item.Sales, item.Keep) = (world.WorthOf(giant, i), world.YearlySales(giant, i), world.YearlyKeep(giant, i));
                }
                view.Steps.Add(item);
            }
            if (world.StepOf(giant) is GiantStep next)
            {
                if (giant.IsBuilding) view.PlanName = next.Plans[giant.Plan].Name;
                else for (int i = 0; i < next.Plans.Count; i++) view.Plans.Add(Plan(next, i, world.PriceOf(giant, next.Plans[i])));
            }
            if (world.TroubleOf(giant) is GiantTrouble trouble)
            {
                (view.Trouble, view.TroubleText, view.AnswerBy) = (trouble.Title, trouble.Text, world.AnswerBy(giant));
                for (int i = 0; i < trouble.Answers.Count; i++)
                {
                    GiantAnswer answer = trouble.Answers[i];
                    view.Answers.Add(new GiantAnswerView { Number = i, Name = answer.Name, About = answer.About, Cost = world.CostOf(giant, answer), Months = answer.Months, Risk = answer.Risk });
                }
            }
            if (giant.Risk.Length > 0) view.Risk = kind.FindTrouble(giant.Risk)!.Answers[giant.RiskAnswer].Name;
            if (giant.Team != null) view.Team = Team(world, giant, giant.Team);
            return view;
        }

        private static TeamView Team(GameWorld world, Giant giant, TeamState team)
        {
            Sport sport = world.SportOf(team);
            LeagueSettings league = world.Settings.Giants!.League;
            var view = new TeamView
            {
                Sport = sport.Id, SportName = sport.Name, Ground = sport.Ground, Color = team.Color, SecondColor = team.SecondColor, Strength = team.Strength, Fans = team.Fans, Seats = world.SeatsSold(team), Plays = world.Plays(giant), Week = team.Week, Weeks = sport.Weeks, Wins = team.Wins, Losses = team.Losses, Ties = team.Ties,
                HasTies = sport.HasTies, Place = team.Place, Teams = team.Others.Count + 1, Titles = team.Titles, Round = team.Round, Left = team.Left.Count, Last = team.Last, StartMonth = sport.StartMonth,
                Television = world.TelevisionOf(team), Tickets = world.TicketsOf(team), FanSales = world.FanSalesOf(team), Staff = world.StaffOf(team), Payroll = world.Payroll(team),
            };
            for (int i = 0; i < league.PayLevels.Count; i++) view.Pay.Add(new TeamLevelView { Money = world.PayrollAt(team, i), Strength = league.Strengths[i], Chosen = i == team.Pay });
            for (int i = 0; i < league.TicketLevels.Count; i++) view.Prices.Add(new TeamLevelView { Money = world.TicketsAt(team, i), Seats = world.SeatsSoldAt(team, i), Chosen = i == team.Tickets });
            for (int i = team.Seasons.Count - 1; i >= 0; i--) view.Seasons.Add(team.Seasons[i]);
            if (team.SeasonYear > 0)
            {
                // All of them have played the same number of games.
                int games = team.Wins + team.Losses + team.Ties;
                view.Table.Add(new LeagueLine { Name = giant.Name, Wins = team.Wins, Losses = team.Losses, Ties = team.Ties, IsOwn = true });
                foreach (LeagueTeam other in team.Others) view.Table.Add(new LeagueLine { Name = world.Estate.Map.Cities[other.City].Name, Wins = other.Wins, Ties = other.Ties, Losses = games - other.Wins - other.Ties });
                int Points(LeagueLine line) => 2 * line.Wins + line.Ties;
                view.Table.Sort((a, b) => Points(a) != Points(b) ? Points(b).CompareTo(Points(a)) : a.IsOwn != b.IsOwn ? a.IsOwn ? -1 : 1 : string.CompareOrdinal(a.Name, b.Name));
                for (int i = 0; i < view.Table.Count; i++) view.Table[i].Place = i > 0 && Points(view.Table[i]) == Points(view.Table[i - 1]) ? view.Table[i - 1].Place : i + 1;
            }
            if (world.StadiumOf(giant) is StadiumGround ground && world.HasEstate)
            {
                view.Lot = GroundReader.NumberOf(ground.Neighborhood, ground.Block);
                view.Town = world.Estate.Map.Neighborhoods[ground.Neighborhood].Name;
            }
            return view;
        }

        /// <summary>Planning a new one. Cities and sports that do not exist fall back to the first that fits.</summary>
        public static GiantStartView? Start(GameWorld world, string id, string city, string sport)
        {
            if (!world.HasGiants || !world.HasEstate || !(world.Settings.Giants!.Find(id) is GiantKind kind)) return null;
            MapSettings map = world.Estate.Map;
            var view = new GiantStartView { Kind = KindOf(world, kind), Cash = world.GetAccount(world.PlayerPerson.Cash).Balance };
            int home = world.CityNow(world.PlayerPerson);
            for (int i = 0; i < map.Cities.Count; i++)
            {
                if (kind.NeedsSea && !world.IsAtSea(i)) continue;
                view.Cities.Add(new GiantCityView { Index = i, Id = map.Cities[i].Id, Place = map.PlaceName(i), About = map.Cities[i].About });
            }
            if (view.Cities.Count == 0) return null;
            view.Cities.Sort((a, b) => map.Cities[a.Index].Size != map.Cities[b.Index].Size ? map.Cities[b.Index].Size.CompareTo(map.Cities[a.Index].Size) : a.Index.CompareTo(b.Index));
            view.City = view.Cities.Find(item => item.Id == city) ?? view.Cities.Find(item => item.Index == home) ?? view.Cities[0];
            view.City.Chosen = true;
            Sport? played = null;
            if (kind.IsTeam)
            {
                List<Sport> all = world.Settings.Giants.League.Sports;
                played = world.Settings.Giants.League.Find(sport) ?? all[0];
                foreach (Sport item in all) view.Sports.Add(new SportView { Id = item.Id, Name = item.Name, FirstName = item.Names.Count == 0 ? kind.FirstName : item.Names[0], Price = world.FirstPrice(kind, kind.Steps[0].Plans[0], view.City.Index, item), Chosen = item == played });
                view.Sport = view.Sports.Find(item => item.Chosen);
                foreach (GiantStepView step in view.Kind.Steps) step.Price = step.Price * played.Size; // Football costs more than hockey.
                if (!world.HasGroundIn(view.City.Index)) view.WhyNot = "There is no ground left for " + played.Ground + " in " + map.Cities[view.City.Index].Name + ". Choose another city.";
            }
            for (int i = 0; i < kind.Steps[0].Plans.Count; i++) view.Plans.Add(Plan(kind.Steps[0], i, world.FirstPrice(kind, kind.Steps[0].Plans[i], view.City.Index, played)));
            return view;
        }
    }
}
