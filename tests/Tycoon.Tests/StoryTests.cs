using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

public class StoryTests
{
    private static readonly RunRules Calm = new() { Surprises = false };

    [Fact]
    public void Stories_go_on_for_weeks_and_all_of_them_end()
    {
        GameWorld world = TestPack.NewWorld(4, Calm);
        var open = new Dictionary<int, Story>();
        var kinds = new HashSet<string>();
        int began = 0, ended = 0;
        for (int day = 0; day < 2 * 365; day++)
        {
            TestPack.Run(world, 1);
            foreach (Company c in world.Companies.Companies)
            {
                Story? story = c.Story;
                if (story == null || story.IsOver || (open.TryGetValue(c.Listing, out Story? known) && known == story)) continue;
                open[c.Listing] = story;
                kinds.Add(story.Kind);
                began++;
            }
            foreach ((int listing, Story story) in open.ToArray())
            {
                Assert.InRange(story.Chance.ToDecimal(), 0m, 1m);
                Assert.NotEmpty(story.Lines);
                Assert.DoesNotContain(story.Lines, line => line.Text.Contains('{') || line.Text.Contains("s's "));
                StorySettings kind = world.Companies.StoryKind(story.Kind)!;
                Assert.True(world.Today.DayNumber - story.Lines[0].Date.DayNumber <= (kind.MostBeats + 1) * (kind.MostDays + 2) + 1, $"{story.Kind} {story.IsOver} {world.Today.DayNumber - story.Lines[0].Date.DayNumber} days: " + string.Join(" / ", story.Lines.Select(l => l.Date.Words + " " + l.Text)) + " " + world.Companies.At(listing)?.State + world.Today.Words);
                if (!story.IsOver) continue;
                open.Remove(listing);
                ended++;
            }
        }
        Assert.InRange(began, 400, 1_100);
        Assert.InRange(began - ended, 0, 130);
        Assert.True(kinds.Count >= 12, kinds.Count + " kinds");
        Assert.Equal(Money.Zero, world.LedgerSum());
    }

    [Fact]
    public void A_story_is_a_fair_bet_between_a_better_and_a_worse_price()
    {
        GameWorld world = TestPack.NewWorld(5, Calm);
        int seen = 0;
        for (int day = 0; day < 500; day++)
        {
            TestPack.Run(world, 1);
            foreach (Story story in world.Companies.Companies.Select(c => c.Story).Where(story => story is { IsOver: false }).Cast<Story>())
            {
                seen++;
                Assert.True(story.MoveIfGood >= Fix.Zero && story.MoveIfBad <= Fix.Zero);
                decimal expected = story.Chance.ToDecimal() * story.MoveIfGood.ToDecimal() + (1 - story.Chance.ToDecimal()) * story.MoveIfBad.ToDecimal();
                Assert.InRange(expected, -0.0001m, 0.0001m);
            }
        }
        Assert.True(seen > 1_000);
    }

    [Fact]
    public void Of_two_rivals_one_wins_what_the_other_loses()
    {
        GameWorld world = TestPack.NewWorld(6, Calm);
        int pairs = 0;
        for (int day = 0; day < 700; day++)
        {
            TestPack.Run(world, 1);
            foreach (Company c in world.Companies.Companies)
            {
                if (c.Story is not { Kind: "contest", IsOver: false } story || world.Companies.At(story.Rival) is not { } other) continue;

                // A company that fails has left the contest. Its rival finishes it alone.
                if (other.State != CompanyState.Listed && other.Story!.IsOver) continue;
                Assert.Equal("contest", other.Story!.Kind);
                Assert.Equal(c.Listing, other.Story.Rival);
                Assert.Equal(1m, story.Chance.ToDecimal() + other.Story.Chance.ToDecimal());
                Assert.Equal(c.Settings.Sector, other.Settings.Sector);
                pairs++;
            }
        }
        Assert.True(pairs > 20);
    }

    [Fact]
    public async Task The_company_page_and_the_list_show_the_same_story_after_a_save()
    {
        var game = new LocalGameService(7, TestPack.Modern);
        while (!game.World.Companies.Companies.Any(c => c.Story is { IsOver: false } story && story.Lines.Count > 1)) game.World.Tick();
        Company company = game.World.Companies.Companies.First(c => c.Story is { IsOver: false } story && story.Lines.Count > 1);
        LocalGameService again = LocalGameService.Open(SaveFile.FromBytes(game.Save("phone", 1).ToBytes()), TestPack.Modern);
        foreach (LocalGameService one in new[] { game, again })
        {
            StoryView view = (await one.GetCompanyAsync(company.Settings.Id))!.Story!;
            StoryView listed = (await one.GetStoriesAsync()).Single(story => story.Quote.Id == company.Settings.Id);
            Assert.Equal(company.Story!.Lines.Select(line => line.Text).Reverse(), view.Lines.Select(line => line.Text));
            Assert.Equal(view.Lines[0].Text, listed.Lines[0].Text);
            Assert.False(view.IsOver);
            Assert.True(view.NoLaterThan >= one.World.Today && view.Next.Length > 0);
        }
        TestPack.Run(again.World, 30);
        TestPack.Run(game.World, 30);
        Assert.Equal(game.World.StateHash(), again.World.StateHash());
    }

    [Fact]
    public void Big_moves_come_with_a_reason()
    {
        GameWorld world = TestPack.NewWorld(8, Calm);
        int days = 0, told = 0;
        for (int day = 0; day < 365; day++)
        {
            for (int hour = 0; hour < 24; hour++)
            {
                world.Tick();
                told += world.TakeEvents().Count(e => e.Kind == GameEventKind.CompanyNews && e.Company.Listing >= 0 && !string.IsNullOrEmpty(e.Company.Text));
            }
            days++;
        }
        Assert.InRange(told, days * 3, days * 9);
    }

    [Fact]
    public void One_runaway_share_cannot_be_the_whole_index()
    {
        static void Set(Listing listing, string what, long value) => typeof(Listing).GetProperty(what)!.SetValue(listing, value);
        List<Listing> listings = Enumerable.Range(0, 20).Select(_ => new Listing()).ToList();
        foreach (Listing listing in listings)
        {
            Set(listing, "Shares", 1_000_000);
            Set(listing, "Last", 1_000_000);
        }
        Set(listings[0], "Last", 1_000_000_000);
        var index = new MarketIndex();
        index.Rebase(listings, i => true);
        Assert.Equal(MarketIndex.StartValue, index.ValueNow(listings));

        // It is worth far more than all others together. Losing 80% takes 80% of its 15% off the index.
        Set(listings[0], "Last", 200_000_000);
        Assert.InRange(index.ValueNow(listings) / (decimal)MarketIndex.StartValue, 0.875m, 0.885m);

        // Ordinary shares count in full.
        Set(listings[0], "Last", 1_000_000);
        index = new MarketIndex();
        index.Rebase(listings, i => true);
        Set(listings[1], "Last", 2_000_000);
        Assert.Equal(1.05m, index.ValueNow(listings) / (decimal)MarketIndex.StartValue);
    }
}
