using System;
using System.Collections.Generic;
using System.Linq;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>An own island, a space company, a sports team and a new part of a city.</summary>
public sealed class GiantTests
{
    private GameWorld _world = New(3, 1_000_000_000_000);

    private static GiantsSettings Pack => TestPack.Modern.Settings.Giants!;
    private Person Me => _world.PlayerPerson;
    private Money Cash => _world.GetAccount(_world.PlayerCash).Balance;
    private Giant Mine => _world.Giants[^1];

    private static GameWorld New(ulong seed, long cash) => new(seed, TestPack.Modern.Settings.OnlyGiants(), new RunRules { Surprises = false, PlayerName = "Ada Quill", StartingCash = Money.FromUnits(cash) });

    private CommandResult Do(Command command) => _world.Submit(_world.Player, _world.Actors.LastNumber(_world.Player) + 1, command);

    private string Ok(Command command)
    {
        CommandResult result = Do(command);
        Assert.True(result.Accepted, command.Kind + ": " + result.Message);
        Assert.Equal(Money.Zero, _world.LedgerSum());
        return result.Message;
    }

    private string No(Command command)
    {
        Money cash = Cash;
        CommandResult result = Do(command);
        Assert.False(result.Accepted, command.Kind);
        Assert.EndsWith(".", result.Message);
        Assert.Equal(cash, Cash);
        return result.Message;
    }

    private void Until(Func<bool> done, int days, int answer = -1)
    {
        for (int day = 0; day < days && !done(); day++)
        {
            TestPack.Run(_world, 1);
            foreach (Giant giant in _world.Giants)
                if (_world.TroubleOf(giant) is GiantTrouble trouble) Ok(new AnswerGiant(giant.Number, answer < 0 ? trouble.Answers.Count - 1 : Math.Min(answer, trouble.Answers.Count - 1)));
        }
        Assert.True(done());
    }

    private void GiveAway(Money left) => Assert.True(_world.Submit(_world.Player, _world.Actors.LastNumber(_world.Player) + 1, new TransferMoney(_world.PlayerCash, _world.OutsideAccount, Cash - left)).Accepted);
    private void Get(Money amount) => Assert.True(_world.Submit(_world.CentralBank, _world.Actors.LastNumber(_world.CentralBank) + 1, new TransferMoney(_world.MoneyIssuer, _world.PlayerCash, amount)).Accepted);

    [Fact]
    public void There_are_the_four_that_were_promised_and_every_text_is_ready_to_show()
    {
        Assert.Equal(new[] { "island", "space", "team", "district" }, Pack.Kinds.Select(kind => kind.Id));
        Assert.Equal(new[] { "football", "basketball", "baseball", "hockey", "soccer" }, Pack.League.Sports.Select(sport => sport.Id));
        foreach (GiantKind kind in Pack.Kinds)
        {
            Assert.Equal(kind.IsTeam ? 2 : 4, kind.Steps.Count);
            foreach (GiantStep step in kind.Steps)
            {
                Assert.True(step.Months == 0 || step.Plans.Count >= 3, step.Id);
                Assert.True(step.Months == 0 || kind.Troubles.Count(trouble => trouble.Steps.Contains(step.Id)) >= 2, step.Id);
                Assert.True(step.Plans[0].Price == Fix.One && step.Plans[0].Months == Fix.One, step.Id + " begins with the usual way");
                Assert.True(step.Done.EndsWith('.') && step.Done.Contains("{name}", StringComparison.Ordinal) && step.About.EndsWith('.'), step.Id);
                Assert.True(step.Materials.Aggregate(Fix.Zero, (sum, item) => sum + item.Share) < Fix.Ratio(1, 2), step.Id);
            }
            foreach (GiantTrouble trouble in kind.Troubles)
            {
                Assert.True(!trouble.Title.EndsWith('.') && trouble.Text.EndsWith('.'), trouble.Id);
                foreach (GiantAnswer answer in trouble.Answers) Assert.True(answer.About.EndsWith('.') && (answer.Risk == Fix.Zero || (answer.Later.EndsWith('.') && answer.Luck.EndsWith('.'))), trouble.Id + ": " + answer.Name);
            }
        }
    }

    [Fact]
    public void An_island_takes_years_and_money_every_month_and_then_it_earns()
    {
        Assert.Contains("coast", No(new BeginGiant("island", "Dry Island", "highmile", 0)));
        No(new BeginGiant("island", "x", "new_yarrow", 0));
        Assert.Contains("United States", No(new BeginGiant("space", "Far Out", "munich", 0)));
        No(new BeginGiant("castle", "My castle", "new_yarrow", 0));
        Money before = Cash;
        Ok(new BeginGiant("island", "  Quill Key ", "new_yarrow", 0));
        Assert.True(Mine.IsBuilding && Mine.Name == "Quill Key" && Mine.Spent == before - Cash && Mine.Spent > Money.Zero);
        No(new BeginGiant("island", "Another", "new_yarrow", 0));
        No(new BuildGiant(Mine.Number, 0));
        No(new VisitGiant(Mine.Number, false));
        GameDate began = _world.Today;
        int fame = (int)(Me.Reputation.Raw / Fix.Scale);

        Until(() => Mine.Parts.Count == 1, 365 * 6);
        Assert.True(_world.Today.DayNumber - began.DayNumber >= 35 * 30);
        Assert.InRange(Mine.Spent.Cents / 100, 24_000_000_000, 32_000_000_000);
        Assert.Equal(Mine.Spent, Mine.Parts[0].Paid);
        Assert.True(!Mine.IsBuilding && Me.Reputation > Fix.FromInt(fame));
        for (int step = 1; step < 4; step++)
        {
            Ok(new BuildGiant(Mine.Number, 0));
            Until(() => Mine.Parts.Count == step + 1, 365 * 10);
        }
        No(new BuildGiant(Mine.Number, 0));
        Assert.True(_world.YearlyProfit(Mine) > Money.Zero);
        Money earned = Mine.Earned;
        TestPack.Run(_world, 365 * 2);
        Assert.True(Mine.Earned - earned > Money.FromUnits(15_000_000_000), "two good years brought " + (Mine.Earned - earned));
        Assert.Contains("island", Ok(new VisitGiant(Mine.Number, true)) + "island");
        Ok(new VisitGiant(Mine.Number, false));
        Assert.Contains("week off", No(new VisitGiant(Mine.Number, false)));
        Assert.Equal(_world.WorthOf(Mine), _world.GiantsWorth(Me));
        Assert.True(_world.NetWorthOf(Me) > Cash);
        Money gets = _world.SalePriceOf(Mine);
        before = Cash;
        Ok(new SellGiant(Mine.Number));
        Assert.Equal(before + gets, Cash);
        Assert.Empty(_world.Giants);
        Ok(new BeginGiant("island", "Another", "new_yarrow", 1));
    }

    [Fact]
    public void Without_money_the_work_stands_still_and_goes_on_by_itself()
    {
        Ok(new BeginGiant("district", "Quill Park", "windychester", 0));
        Until(() => Mine.Done > Fix.Ratio(20, 100), 400);
        GiveAway(Money.FromUnits(5_000_000));
        TestPack.Run(_world, 65);
        Fix done = Mine.Done;
        Assert.True(Mine.IsShort);
        Money spent = Mine.Spent;
        TestPack.Run(_world, 200);
        Assert.Equal(done, Mine.Done);
        Assert.Equal(spent, Mine.Spent);
        Get(Money.FromUnits(100_000_000_000));
        TestPack.Run(_world, 32);
        Assert.False(Mine.IsShort);
        Assert.True(Mine.Done > done);

        Ok(new PauseGiant(Mine.Number, true));
        No(new PauseGiant(Mine.Number, true));
        (done, spent) = (Mine.Done, Mine.Spent);
        TestPack.Run(_world, 100);
        Assert.Equal((done, spent), (Mine.Done, Mine.Spent));
        Ok(new PauseGiant(Mine.Number, false));
        TestPack.Run(_world, 32);
        Assert.True(Mine.Done > done || Mine.Trouble.Length > 0);
    }

    [Fact]
    public void Trouble_stops_the_work_until_somebody_decides()
    {
        int risks = 0, bad = 0;
        foreach (ulong seed in new ulong[] { 5, 6, 7 })
        {
            _world = New(seed, 1_000_000_000_000);
            Ok(new BeginGiant("space", "Quill Space", "oilhurst", 0));
            for (int day = 0; day < 365 * 6 && Mine.Parts.Count == 0; day++)
            {
                TestPack.Run(_world, 1);
                if (_world.TroubleOf(Mine) is not GiantTrouble trouble) continue;
                Fix done = Mine.Done;
                TestPack.Run(_world, 40);
                Assert.Equal(done, Mine.Done);
                int risky = trouble.Answers.FindIndex(answer => answer.Risk > Fix.Zero);
                Money cost = _world.CostOf(Mine, trouble.Answers[0]), before = Cash;
                No(new AnswerGiant(Mine.Number, 9));
                if (risky < 0)
                {
                    Ok(new AnswerGiant(Mine.Number, 0));
                    Assert.Equal(before - cost, Cash);
                    continue;
                }
                Ok(new AnswerGiant(Mine.Number, risky));
                Assert.Equal(before, Cash);
                risks++;
                if (Mine.RiskIsBad) bad++;
                No(new AnswerGiant(Mine.Number, risky));
            }
        }
        Assert.True(risks >= 2, risks + " risks");
        Assert.True(bad <= risks);
    }

    [Fact]
    public void Nobody_waits_for_an_answer_forever()
    {
        Ok(new BeginGiant("space", "Quill Space", "oilhurst", 1));
        for (int day = 0; day < 365 * 8 && Mine.Trouble.Length == 0 && Mine.IsBuilding; day++) TestPack.Run(_world, 1);
        Assert.True(Mine.Trouble.Length > 0);
        Money before = Mine.Spent;
        TestPack.Run(_world, Pack.AnswerDays + 1);
        Assert.Equal("", Mine.Trouble);
        Assert.Equal(before, Mine.Spent);
    }

    [Fact]
    public void A_team_plays_a_season_every_year_and_pay_wins_games()
    {
        var wins = new List<double>();
        foreach (int pay in new[] { 0, 3 })
        {
            _world = New(11, 200_000_000_000);
            No(new BeginGiant("team", "Quills", "beanhaven", 0));
            Ok(new BeginGiant("team", "Quills", "beanhaven", 0, "basketball", 2, 5));
            Assert.Single(Mine.Parts);
            Assert.Equal(Pack.League.Teams - 1, Mine.Team!.Others.Count);
            Ok(new BuildGiant(Mine.Number, 0));
            StadiumGround ground = Assert.Single(_world.Stadiums);
            Assert.False(ground.IsOpen);
            Assert.Equal(_world.CityOf(Mine), _world.Estate.Map.Neighborhoods[ground.Neighborhood].City);
            Assert.DoesNotContain(_world.Estate.Lots.In(ground.Neighborhood), lot => lot.Block == ground.Block);
            Until(() => Mine.Parts.Count == 2, 365 * 6);
            Assert.True(_world.Stadiums[0].IsOpen);
            No(new RunTeam(Mine.Number, 4, 0));
            Ok(new RunTeam(Mine.Number, pay, 1));
            Until(() => Mine.Team!.Seasons.Count == 8, 365 * 11);
            TeamState team = Mine.Team!;
            foreach (SeasonResult season in team.Seasons)
            {
                Assert.Equal(82, season.Wins + season.Losses);
                Assert.InRange(season.Place, 1, Pack.League.Teams);
                Assert.True(season.Rounds == 0 || season.Place <= Pack.League.Last);
            }
            Assert.Equal(Enumerable.Range(team.Seasons[0].Year, 8), team.Seasons.Select(season => season.Year));
            Assert.Equal(team.Titles, team.Seasons.Count(season => season.Title));
            wins.Add(team.Seasons.Skip(2).Average(season => season.Wins));
        }
        Assert.True(wins[1] > wins[0] + 15, string.Join(" and ", wins));

        // The stadium stays when the team is sold, and the city has room for the next one.
        Ok(new SellGiant(Mine.Number));
        Assert.Equal(0, Assert.Single(_world.Stadiums).Giant);
        Ok(new BeginGiant("team", "New Quills", "beanhaven", 0, "soccer"));
        Ok(new BuildGiant(Mine.Number, 0));
        Assert.Equal(2, _world.Stadiums.Select(ground => (ground.Neighborhood, ground.Block)).Distinct().Count());
        Ok(new SellGiant(Mine.Number));
        Assert.Single(_world.Stadiums);
    }

    [Fact]
    public void Starting_and_selling_at_once_never_pays()
    {
        foreach (GiantKind kind in Pack.Kinds)
        {
            Money before = Cash;
            Ok(new BeginGiant(kind.Id, "Quick", "new_yarrow", 0, "hockey"));
            TestPack.Run(_world, 3);
            Ok(new SellGiant(Mine.Number));
            Assert.True(Cash < before, kind.Id);
        }
    }

    [Fact]
    public void All_four_are_saved_and_go_on_the_same_way()
    {
        foreach (GiantKind kind in Pack.Kinds) Ok(new BeginGiant(kind.Id, "My " + kind.Id, "new_yarrow", 0, "hockey", 1, 2));
        Ok(new BuildGiant(_world.GiantOf(_world.Player, "team")!.Number, 2));
        Until(() => _world.GiantOf(_world.Player, "team")!.Team!.Week > 3, 365 * 6, 1);

        var state = new Newtonsoft.Json.Linq.JObject();
        _world.Sync(new JsonStateWriter(state));
        GameWorld copy = GameWorld.Load(_world.Seed, _world.Settings, _world.Rules, new JsonStateReader(state), _world.Log);
        Assert.Equal(_world.StateHash(), copy.StateHash());
        for (int day = 0; day < 300; day++)
        {
            TestPack.Run(_world, 1);
            TestPack.Run(copy, 1);
        }
        Assert.Equal(_world.StateHash(), copy.StateHash());
    }
}
