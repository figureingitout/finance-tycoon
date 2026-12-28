using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Recessions, booms, hacks and everything else that happens to the whole world.</summary>
public class EventTests
{
    private static RunRules Calm => new() { Surprises = false };

    private static CommandResult Start(GameWorld world, string kind, string place = "", bool atOnce = true) =>
        world.Submit(world.GameOwner, world.Actors.LastNumber(world.GameOwner) + 1, new OwnerAction(OwnerReason.Test, new StartEvent(kind, place, atOnce)));

    [Fact]
    public void Events_begin_show_signs_and_end_and_never_pile_up()
    {
        int began = 0, nothing = 0, happened = 0;
        var kinds = new HashSet<string>();
        for (ulong seed = 1; seed <= 6; seed++)
        {
            GameWorld world = TestPack.NewWorld(seed, Calm);
            int last = 0;
            for (int day = 0; day < 1_100; day++)
            {
                TestPack.Run(world, 1);
                List<WorldEvent> open = world.WorldEvents.Where(item => !item.IsOver).ToList();
                Assert.InRange(open.Count, 0, 3);
                Assert.True(open.Select(item => world.EventKind(item.Kind)!.Group).Distinct().Count() >= open.Count - 1);
                if (day < 80) Assert.Empty(world.WorldEvents);
                last = Math.Max(last, world.WorldEvents.Select(item => item.Number).DefaultIfEmpty().Max());
                foreach (WorldEvent item in open)
                {
                    Assert.InRange(world.Today.DayNumber - item.Began.DayNumber, 0, 900);
                    Assert.True(item.Chance > Fix.Zero && item.Chance < Fix.One);
                }
            }
            began += last;
            foreach (WorldEvent item in world.WorldEvents)
            {
                kinds.Add(item.Kind);
                if (item.HasStruck) happened++;
                else if (item.IsOver) nothing++;
                Assert.Equal(item.Lines.Count, item.Lines.Select(line => line.Text).Distinct().Count());
            }
            Assert.Equal(Money.Zero, world.LedgerSum());
        }
        Assert.InRange(began, 14, 50);
        Assert.True(nothing >= 2 && happened >= 5, nothing + " came to nothing, " + happened + " happened");
        Assert.True(kinds.Count >= 6, kinds.Count + " kinds");
    }

    [Fact]
    public void Every_headline_leaves_a_fair_bet_and_hides_the_end()
    {
        foreach (string kind in TestPack.Modern.Settings.Events!.Kinds.Select(item => item.Id))
        {
            GameWorld world = TestPack.NewWorld(3, Calm);
            TestPack.Run(world, 20);
            Assert.True(Start(world, kind, "", false).Accepted);
            WorldEvent item = world.WorldEvents.Single();
            Assert.Equal(world.EventKind(kind)!.Signs == null, item.HasStruck);
            Assert.False(Start(world, kind).Accepted);
            for (int day = 0; day < 700 && !item.IsOver; day++)
            {
                foreach (EventMove move in new[] { (Sector?)null }.Concat(Enum.GetValues<Sector>().Cast<Sector?>()).Select(sector => Move(world, item, sector, false)).Append(Move(world, item, null, true)).OfType<EventMove>())
                {
                    decimal chance = item.Chance.ToDecimal(), expected = chance * move.IfYes.ToDecimal() + (1 - chance) * move.IfNo.ToDecimal();
                    Assert.InRange(expected, -0.0001m, 0.0001m);
                }
                TestPack.Run(world, 1);
            }
            Assert.True(item.IsOver, kind);
        }
    }

    private static EventMove? Move(GameWorld world, WorldEvent item, Sector? sector, bool city) =>
        world.MovesOf(item, sector, city, out Fix ifYes, out Fix ifNo) ? new EventMove { Sector = sector, IsCity = city, IfYes = ifYes, IfNo = ifNo } : null;

    [Fact]
    public void A_recession_moves_shares_jobs_and_news_at_once()
    {
        GameWorld with = TestPack.NewWorld(8, new RunRules { Mode = GameMode.Sandbox, Surprises = false, WorldEvents = false }), without = TestPack.NewWorld(8, new RunRules { Mode = GameMode.Sandbox, Surprises = false, WorldEvents = false });
        TestPack.Run(with, 40);
        TestPack.Run(without, 40);
        Assert.Equal(without.Index.Value, with.Index.Value);
        Assert.True(Start(with, "recession").Accepted);
        with.TakeEvents();
        Assert.Contains(with.WorldEvents[0].Lines[0].Text, new[] { "Spending drops across the country. A slump has begun", "Customers stay away and orders dry up. A slump has begun" });
        TestPack.Run(with, 7);
        TestPack.Run(without, 7);
        Assert.InRange((decimal)with.Index.Value / without.Index.Value, 0.65m, 0.93m);
        TestPack.Run(with, 300);
        TestPack.Run(without, 300);
        Assert.True(with.Macro.Unemployment > without.Macro.Unemployment);
        Assert.Equal(Money.Zero, with.LedgerSum());
    }

    [Fact]
    public void Prices_of_homes_move_with_the_news_in_that_city_only()
    {
        GameWorld world = TestPack.NewWorld(4, Calm);
        TestPack.Run(world, 5);
        List<int> homes = new();
        for (int town = 0; town < world.Estate.Map.Neighborhoods.Count; town++) homes.Add(world.Estate.Lots.In(town).First(lot => world.Estate.Of(lot).Building >= 0).Number);
        Money Worth(int lot) => world.Estate.ValueOf(world.Estate.Find(lot) ?? world.Estate.Of(world.Estate.Lots.Find(lot)!));
        List<Money> before = homes.Select(Worth).ToList();
        Assert.True(Start(world, "property_crash", world.Estate.Map.Cities[2].Id).Accepted);
        for (int town = 0; town < homes.Count; town++)
        {
            decimal change = (decimal)Worth(homes[town]).Cents / before[town].Cents;
            if (world.Estate.Map.Neighborhoods[town].City == 2) Assert.InRange(change, 0.70m, 0.97m);
            else Assert.Equal(1m, change);
        }
    }

    [Fact]
    public void A_sandbox_game_without_events_stays_calm()
    {
        var rules = new RunRules { Mode = GameMode.Sandbox, WorldEvents = false };
        Assert.Null(rules.Problem());
        Assert.NotNull(new RunRules { Mode = GameMode.WealthTarget, Target = Money.FromUnits(1_000_000), WorldEvents = false }.Problem());
        for (ulong seed = 1; seed <= 3; seed++)
        {
            GameWorld world = TestPack.NewWorld(seed, new RunRules { Mode = GameMode.Sandbox, WorldEvents = false });
            for (int month = 0; month < 36; month++)
            {
                TestPack.Run(world, 30);
                Assert.DoesNotContain(world.TakeEvents(), item => item.Kind == GameEventKind.WorldNews);
            }
            Assert.Empty(world.WorldEvents);
        }
    }

    [Fact]
    public async Task The_news_leads_to_the_page_about_it()
    {
        var game = new LocalGameService(5, TestPack.Modern, Calm);
        for (int hour = 0; hour < 240; hour++) game.Step();
        Assert.True(Start(game.World, "bank_panic", "", false).Accepted);
        game.Step();
        EventsView view = await game.GetEventsAsync();
        EventView item = view.Events.Single();
        Assert.True(view.AreOn && !item.HasHappened && !item.IsOver && item.Lines.Count == 1 && item.Moves.Count >= 2 && item.Next.Length > 0 && item.NoLaterThan > game.World.Today);
        NewsItem news = (await game.GetNewsAsync(NewsGroup.Economy)).First(line => line.Topic == NoticeTopic.World);
        Assert.Equal((item.Lines[0].Text, item.Number.ToString()), (news.Text, news.Company));
        while (!game.World.WorldEvents[0].IsOver && !game.World.WorldEvents[0].HasStruck) game.Step();
        if (game.World.WorldEvents[0].HasStruck) Assert.Contains(await game.GetNewsAsync(NewsGroup.You), line => line.Topic == NoticeTopic.World && line.Company == item.Number.ToString());
    }

    [Fact]
    public void Events_go_on_the_same_way_after_saving()
    {
        var game = new LocalGameService(11, TestPack.Modern, Calm);
        TestPack.Run(game.World, 30);
        Assert.True(Start(game.World, "industry_boom", ((int)Sector.Technology).ToString(), false).Accepted);
        TestPack.Run(game.World, 1);
        Assert.Equal("", Start(game.World, "property_boom") is { Accepted: false } no ? no.Message : "");
        TestPack.Run(game.World, 25);
        LocalGameService again = LocalGameService.Open(SaveFile.FromBytes(game.Save("phone", 1).ToBytes()), TestPack.Modern);
        Assert.Equal(game.World.StateHash(), again.World.StateHash());
        TestPack.Run(game.World, 60);
        TestPack.Run(again.World, 60);
        Assert.Equal(game.World.StateHash(), again.World.StateHash());
        Assert.True(again.World.WorldEvents.Sum(item => item.Lines.Count) > 3);
    }
}
