using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>What happens to the player, what they do about it, and what comes of it years later.</summary>
public sealed class ChoiceTests
{
    private static readonly WorldSettings Settings = TestPack.Modern.Settings.OnlyStories();
    private static readonly ChoicesSettings Pack = TestPack.Modern.Settings.Choices!;
    private static long _number;

    private static GameWorld World(long cash = 60_000, ulong seed = 1) => new(seed, Settings, new RunRules { StartingCash = Money.FromUnits(cash), Surprises = false });

    private static CommandResult Do(GameWorld world, Command command) => world.Submit(world.Player, Interlocked.Increment(ref _number), command);

    private static Money Cash(GameWorld world) => world.GetAccount(world.PlayerCash).Balance;

    private static List<Notice> Days(GameWorld world, int days, Func<bool>? until = null)
    {
        var told = new List<Notice>();
        for (int day = 0; day < days && until?.Invoke() != true; day++)
        {
            for (int hour = 0; hour < 24; hour++) world.Tick();
            foreach (GameEvent item in world.TakeEvents()) if (item.Kind == GameEventKind.Personal && item.Notice.Topic == NoticeTopic.Choice) told.Add(item.Notice);
        }
        Assert.Equal(Money.Zero, world.LedgerSum());
        return told;
    }

    private static Choice Next(GameWorld world, int days = 300)
    {
        Days(world, days, () => world.OpenChoice != null);
        Assert.NotNull(world.OpenChoice);
        return world.OpenChoice!;
    }

    // ---- The stories ------------------------------------------------------------------------------------

    /// <summary>How many times what is put in comes back on average, and after how many days, if the player always does the best thing.</summary>
    private static (double Back, double Days) Worth(ChoiceOption option)
    {
        double back = 0, days = 0;
        foreach (ChoiceEnd end in option.Ends)
        {
            double chance = (double)end.Chance.ToDecimal(), wait = (end.DaysFrom + end.DaysTo) / 2.0;
            (double later, double more) = end.Then.Length == 0 ? ((double)end.Back.ToDecimal(), 0) : Pack.Find(end.Then)!.Options.Where(next => next.Cost == null).Select(Worth).Max();
            back += chance * later;
            days += chance * (wait + more);
        }
        return (back, days);
    }

    [Fact]
    public void No_way_to_answer_is_a_sure_way_to_get_rich()
    {
        Assert.True(Pack.Stories.Count >= 45);
        foreach (ChoiceStory story in Pack.Stories)
        {
            foreach (ChoiceOption option in story.Options)
            {
                string name = story.Id + ", " + option.Label;
                if (option.Cost == null)
                {
                    // What is given away is small, and never grows with a fortune beyond a few percent.
                    if (option.Gain != null) Assert.True(option.Gain.Share <= Fix.Ratio(1, 100) || option.Gain.Most <= Money.FromUnits(10_000), name);
                    foreach (ChoiceEnd end in option.Ends) if (end.Gain != null) Assert.True(end.Gain.Share <= Fix.Ratio(3, 100) || end.Gain.Most <= Money.FromUnits(10_000), name);
                    continue;
                }
                (double back, double days) = Worth(option);
                Assert.True(option.Cost.Share <= Fix.Ratio(6, 100), name);
                Assert.True(back <= 1.6, name + " brings back " + back);

                bool isSmall = (back - 1) * (double)option.Cost.Share.ToDecimal() <= 0.0025;

                // Long waits may pay like shares. Short ones pay so little of a fortune that they do not matter.
                double yearly = Math.Pow(Math.Max(back, 0.01), 365.25 / Math.Max(days, 1)) - 1;
                Assert.True(yearly <= 0.22 || isSmall, name + " pays " + yearly + " a year");
                if (back > 1 && !isSmall) Assert.True(option.Ends.Exists(end => end.Then.Length == 0 && end.Back < Fix.One) || option.Ends.Exists(end => end.Then.Length > 0), name + " cannot go wrong");
            }
        }
    }

    [Fact]
    public void Every_text_can_be_told_without_open_blanks()
    {
        GameWorld world = World(3_000_000);
        foreach (ChoiceStory story in Pack.Stories)
        {
            var choice = new Choice { Story = story.Id, FirstName = "Maximiliana", LastName = "Featherstonehaugh", City = "San Francisco", Subject = 1, SubjectName = "Featherstone & Company" };
            foreach (ChoiceOption option in story.Options) choice.Costs.Add(option.Cost != null ? 123_456_700_000 : option.Gain != null ? -123_456_700_000 : 0);
            var texts = new List<string> { world.TitleOf(choice), world.TextOf(choice), world.SaysOf(choice) };
            for (int i = 0; i < story.Options.Count; i++)
            {
                texts.Add(world.Filled(story.Options[i].Label, choice, i));
                texts.Add(world.Filled(story.Options[i].Detail, choice, i));
                texts.Add(world.Filled(story.Options[i].Reply, choice, i));
                for (int end = 0; end < story.Options[i].Ends.Count; end++)
                {
                    (choice.Picked, choice.End, choice.IsOver, choice.Amount) = (i, end, true, Money.FromUnits(1_234_567_000));
                    texts.Add(world.EndOf(choice));
                    Assert.NotEqual("", texts[^1]);
                }
            }
            Assert.All(texts, text => Assert.False(text.Contains('{') || text.Contains('}') || text.Contains("  ") || text.Contains("$0"), story.Id + ": " + text));
            Assert.True(story.Options.Count is 2 or 3);
            Assert.Contains(story.Options, option => option.Cost == null);
        }
    }

    [Fact]
    public void Every_story_that_goes_on_is_reached_and_nothing_else_leads_there()
    {
        List<string> later = Pack.Stories.SelectMany(story => story.Options).SelectMany(option => option.Ends).Select(end => end.Then).Where(id => id.Length > 0).Distinct().OrderBy(id => id, StringComparer.Ordinal).ToList();
        Assert.Equal(Pack.Stories.Where(story => story.OnlyLater).Select(story => story.Id).OrderBy(id => id, StringComparer.Ordinal), later);
    }

    // ---- In a game --------------------------------------------------------------------------------------

    [Fact]
    public void A_choice_comes_up_is_decided_once_and_ends_later()
    {
        GameWorld world = World(3_000_000);
        Assert.Null(world.OpenChoice);
        var told = 0;
        for (int i = 0; i < 8; i++)
        {
            Choice choice = Next(world);
            ChoiceStory story = world.StoryOf(choice);
            Assert.False(Do(world, new Decide(choice.Number, story.Options.Count)).Accepted);
            Assert.False(Do(world, new Decide(choice.Number, -1)).Accepted);
            Assert.False(Do(world, new Decide(choice.Number + 1, 0)).Accepted);
            Money before = Cash(world);
            CommandResult result = Do(world, new Decide(choice.Number, 0));
            Assert.True(result.Accepted && result.Message.Length > 5, result.Message);
            Assert.Equal(before - choice.CostOf(0) + choice.GainOf(0), Cash(world));
            Assert.False(Do(world, new Decide(choice.Number, 0)).Accepted);
            Assert.Null(world.OpenChoice);
            if (choice.IsOver) continue;
            Assert.Equal("", world.EndOf(choice));
            told += Days(world, 4_000, () => choice.IsOver).Count(notice => notice.Listing == choice.Number && notice.Text == world.EndOf(choice));
            Assert.True(choice.IsOver);
        }
        Assert.True(told >= 3, told + " ends");
    }

    [Fact]
    public void Nothing_is_lost_by_letting_a_choice_pass()
    {
        GameWorld world = World(3_000_000);
        Choice choice = Next(world);
        List<Notice> told = Days(world, 40, () => !choice.IsOpen);
        Assert.Equal(Choice.Passed, choice.Picked);
        Assert.Equal("", world.EndOf(choice));
        Assert.Contains(told, notice => notice.Text.StartsWith("You let it pass", StringComparison.Ordinal) && notice.Listing == choice.Number);
        Assert.False(Do(world, new Decide(choice.Number, 0)).Accepted);
    }

    [Fact]
    public void What_costs_more_than_there_is_cannot_be_picked()
    {
        GameWorld world = World(3_000_000);
        for (int i = 0; i < 30; i++)
        {
            Choice choice = Next(world);
            int option = choice.Costs.FindIndex(cost => cost > 0);
            if (option < 0)
            {
                Do(world, new Decide(choice.Number, 0));
                continue;
            }
            Assert.True(Do(world, new TransferMoney(world.PlayerCash, world.OutsideAccount, Cash(world) - choice.CostOf(option) + Money.FromCents(1))).Accepted);
            CommandResult result = Do(world, new Decide(choice.Number, option));
            Assert.Equal(CommandCode.NotEnoughMoney, result.Code);
            Assert.True(choice.IsOpen);
            Assert.True(Do(world, new Decide(choice.Number, choice.Costs.FindIndex(cost => cost <= 0))).Accepted);
            return;
        }
        Assert.Fail("No choice with a price came up.");
    }

    [Fact]
    public void A_choice_about_a_building_that_is_sold_gives_back_what_would_have_come()
    {
        for (ulong seed = 1; seed < 12; seed++)
        {
            GameWorld world = World(30_000_000, seed);
            Days(world, 5);
            List<Holding> offered = Enumerable.Range(0, 24).SelectMany(n => world.Estate.Lots.In(n)).Select(world.Estate.Of).Where(item => item.Owner == null && item.Building >= 0 && item.Tenant < 0 && world.Estate.ListingOf(item).ForSale && world.Estate.AuctionOf(item.Lot) == null).Take(6).ToList();
            foreach (Holding lot in offered)
            {
                if (Do(world, new BuyLot(lot.Lot, world.Estate.ListingOf(lot).Asking, Money.Zero, 0, false)).Accepted) Do(world, new SetLetting(lot.Lot, true, Fix.One, Care.Full, true));
            }
            if (!world.Estate.Holdings.Any(item => item.Owner == world.Player)) continue;
            for (int i = 0; i < 12; i++)
            {
                Choice choice = Next(world);
                ChoiceStory story = world.StoryOf(choice);
                int option = story.About is ChoiceAbout.Building or ChoiceAbout.LetBuilding ? story.Options.FindIndex(item => item.Ends.Count > 0) : -1;
                Do(world, new Decide(choice.Number, Math.Max(0, option)));
                if (option < 0 || !choice.IsWaiting) continue;
                Assert.Equal(world.AddressOf(world.Estate.Find(choice.Subject)!), choice.SubjectName);
                Assert.True(Do(world, new SellLot(choice.Subject, Money.FromUnits(1_000))).Accepted);
                Days(world, 200, () => choice.IsOver || world.Estate.Find(choice.Subject)!.Owner != world.Player);
                if (choice.IsOver) continue;
                Days(world, 3_000, () => choice.IsOver);
                Assert.Equal(Choice.Faded, choice.End);
                Assert.StartsWith("Things changed", world.EndOf(choice));
                return;
            }
        }
        Assert.Fail("No choice about a building came up.");
    }

    [Fact]
    public void The_same_story_does_not_come_back_for_years()
    {
        GameWorld world = World(5_000_000);
        var told = new Dictionary<string, GameDate>();
        int count = 0;
        for (GameDate end = world.Today.AddDays(12 * 365); world.Today < end;)
        {
            Days(world, 400, () => world.OpenChoice != null);
            if (world.OpenChoice is not Choice choice) continue;
            if (told.TryGetValue(choice.Story, out GameDate last)) Assert.True(choice.On.DayNumber - last.DayNumber >= Pack.AgainAfterYears * 365, choice.Story);
            told[choice.Story] = choice.On;
            count++;
            Do(world, new Decide(choice.Number, world.StoryOf(choice).Options.Count - 1));
        }
        Assert.InRange(count, 25, 70);
        Assert.True(told.Count >= 20, told.Count + " different stories");
        Assert.True(world.Choices.Count <= 60);
    }

    [Fact]
    public void How_it_turns_out_does_not_change_by_loading_again()
    {
        GameWorld world = World(3_000_000);
        Choice choice = Next(world);
        var state = new JObject();
        world.Sync(new JsonStateWriter(state));
        GameWorld Open() => GameWorld.Load(world.Seed, Settings, world.Rules, new JsonStateReader(state), world.Log);
        var ends = new HashSet<(int, long)>();
        for (int i = 0; i < 4; i++)
        {
            GameWorld again = Open();
            Choice same = again.OpenChoice!;
            Days(again, i); // Waiting a day or two before deciding does not draw again either.
            Do(again, new Decide(same.Number, 0));
            ends.Add((same.End, same.Due.DayNumber - same.PickedOn.DayNumber));
        }
        Assert.Single(ends);
        Assert.Equal(choice.Number, Open().OpenChoice!.Number);
    }

    [Fact]
    public void The_rest_of_the_world_is_the_same_whatever_the_player_decides()
    {
        GameWorld one = World(2_000_000), other = World(2_000_000);
        Choice first = Next(one), second = Next(other);
        Assert.Equal((first.Story, first.Number, first.On), (second.Story, second.Number, second.On));
        Assert.True(Do(one, new Decide(first.Number, 0)).Accepted);
        Days(one, 90);
        Days(other, 90);
        Assert.Equal(one.Macro.PriceLevel, other.Macro.PriceLevel);
        Assert.Equal(one.RichList().Select(entry => entry.Person.Name), other.RichList().Select(entry => entry.Person.Name));
    }

    [Fact]
    public async Task The_page_hides_how_it_will_turn_out()
    {
        var game = new LocalGameService(3, TestPack.Modern, new RunRules { StartingCash = Money.FromUnits(3_000_000), Surprises = false });
        for (int day = 0; day < 60 && game.World.OpenChoice == null; day++) game.Pass(24);
        ChoicesView choices = await game.GetChoicesAsync();
        ChoiceView open = choices.Open!;
        Assert.True(choices.Exist && open.IsOpen && open.Options.Count >= 2 && open.End == "" && open.Picked == "");
        Assert.All(open.Options, option => Assert.True(option.Cost == Money.Zero || (option.Label + option.Detail).Contains(option.Cost.ToString().TrimEnd('0').TrimEnd('.')) || option.Detail.Contains('$') || option.Label.Contains('$')));
        NewsItem news = (await game.GetNewsAsync(NewsGroup.You)).First(item => item.Topic == NoticeTopic.Choice);
        Assert.Equal(open.Number.ToString(), news.Company);
        for (int i = 0; i < open.Options.Count && game.World.OpenChoice != null; i++) await game.SubmitAsync(new Decide(open.Number, i));
        ChoiceView after = (await game.GetChoicesAsync()).Find(open.Number)!;
        Assert.True(!after.IsOpen && after.Picked.Length > 0 && after.Reply.Length > 0 && after.End == "");
        Assert.Equal(game.World.Choices[^1].IsWaiting, after.IsWaiting);
        var again = LocalGameService.Open(SaveFile.FromBytes(game.Save("phone", 1).ToBytes()), TestPack.Modern);
        Assert.Equal(after.Reply, (await again.GetChoicesAsync()).Find(open.Number)!.Reply);
        for (int hour = 0; hour < 24 * 40; hour++)
        {
            game.Step();
            again.Step();
        }
        Assert.Equal(game.World.StateHash(), again.World.StateHash());
    }
}
