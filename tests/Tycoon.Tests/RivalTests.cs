using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>The people who race the player: who they are, what they bid, what they say and what they remember.</summary>
public sealed class RivalTests : IDisposable
{
    private static readonly WorldSettings Settings = TestPack.Modern.Settings;
    private static long _number;
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "tycoon-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private static GameWorld World(long cash = 60_000, ulong seed = 1) => new(seed, Settings, new RunRules { StartingCash = Money.FromUnits(cash), Surprises = false });

    private static CommandResult Do(GameWorld world, Command command) => world.Submit(world.Player, Interlocked.Increment(ref _number), command);

    private static List<string> Days(GameWorld world, int days, Action? each = null)
    {
        var told = new List<string>();
        for (int day = 0; day < days; day++)
        {
            for (int hour = 0; hour < 24; hour++) world.Tick();
            foreach (GameEvent item in world.TakeEvents())
                if (item.Kind == GameEventKind.Personal && item.Notice.Topic == NoticeTopic.Rival) told.Add(item.Notice.Text);
            each?.Invoke();
        }
        Assert.Equal(Money.Zero, world.LedgerSum());
        return told;
    }

    private static Money Cash(GameWorld world) => world.GetAccount(world.PlayerCash).Balance;

    private static void SetCash(GameWorld world, long units)
    {
        Money change = Money.FromUnits(units) - Cash(world);
        if (change > Money.Zero) world.Submit(world.CentralBank, Interlocked.Increment(ref _number), new TransferMoney(world.MoneyIssuer, world.PlayerCash, change));
        else Do(world, new TransferMoney(world.PlayerCash, world.OutsideAccount, Money.Zero - change));
    }

    [Fact]
    public void A_rich_player_meets_three_different_people_one_after_the_other()
    {
        GameWorld world = World(20_000_000);
        Assert.Empty(world.Rivals);
        List<string> told = Days(world, 40);
        Assert.Empty(told);
        told = Days(world, 140);
        Assert.Equal(3, world.Rivals.Count);
        Assert.Equal(new[] { 0, 1, 2 }, world.Rivals.Select(rival => rival.Place));
        Assert.Equal(3, world.Rivals.Select(rival => rival.Style).Distinct().Count());
        Assert.Equal(3, world.Rivals.Select(rival => rival.Name).Distinct().Count());
        Assert.NotEqual(0, world.Rivals[2].Rich);
        Assert.Contains(world.RichList(), item => item.Person.Number == world.Rivals[2].Rich && item.Person.Name == world.Rivals[2].Name);
        foreach (Rival rival in world.Rivals)
        {
            if (rival.Place > 0) Assert.True(rival.IsAhead && world.WorthOf(rival) > world.NetWorthOf(world.PlayerPerson));
            Assert.Contains(told, text => text.StartsWith(rival.Name + ": ", StringComparison.Ordinal));
            Assert.InRange(rival.Lots.Count, 0, 6);
            foreach (RivalLot lot in rival.Lots) Assert.Null(world.Estate.Find(lot.Lot)!.Owner);
        }
        Assert.Contains(world.Rivals, rival => rival.Lots.Count > 0);
        Assert.All(told, text => Assert.DoesNotContain("{", text));

        // Somebody has something to say about every month, and nobody talks all the time.
        Assert.InRange(Days(world, 360).Count, 9, 30);
    }

    [Fact]
    public void A_beginner_meets_one_person_close_by_and_no_more()
    {
        GameWorld world = World(3_000);
        Days(world, 200);
        Rival rival = Assert.Single(world.Rivals);
        Assert.Equal(0, rival.Rich);
        Assert.InRange(world.WorthOf(rival).Cents, 1_200_000, 6_000_000);
    }

    [Fact]
    public void Every_line_can_be_said_and_holds_no_open_blanks()
    {
        GameWorld world = World(20_000_000);
        Days(world, 180);
        RivalsSettings pack = Settings.Rivals!;
        for (int style = 0; style < pack.Styles.Count; style++)
        {
            Rival rival = world.Rivals[0];
            rival.Style = style;
            for (var cause = RivalCause.Hello; cause < RivalCause.Thanks; cause++)
            {
                Assert.True(pack.Styles[style].Lines[(int)cause].Count >= 2);
                for (int line = 0; line < pack.Styles[style].Lines[(int)cause].Count; line++)
                {
                    var remark = new RivalRemark { Cause = cause, Line = line, On = world.Today, Amount = Money.FromUnits(1_234_567_890_123), Lot = world.Estate.Lots.In(0)[0].Number, Answer = RivalAnswer.Kind };
                    string said = world.LineOf(rival, remark), back = world.ReplyOf(rival, remark);
                    Assert.DoesNotContain('{', said + back);
                    Assert.InRange(said.Length, 5, 150);
                }
            }
        }
    }

    [Fact]
    public void Kind_words_make_a_friend_and_teasing_makes_a_bidder()
    {
        GameWorld friend = World(20_000_000), foe = World(20_000_000);
        foreach ((GameWorld world, RivalAnswer answer) in new[] { (friend, RivalAnswer.Kind), (foe, RivalAnswer.Tease) })
        {
            Days(world, 180);
            while (world.Estate.Auctions.Count < 20) Days(world, 1);
            foreach (Rival rival in world.Rivals)
            {
                for (int i = 0; i < 12; i++)
                {
                    rival.Remarks.Add(new RivalRemark { Cause = RivalCause.GoodMonth, On = world.Today, Amount = Money.FromUnits(5) });
                    CommandResult result = Do(world, new AnswerRival(rival.Number, answer));
                    Assert.True(result.Accepted, result.Message);
                    Assert.StartsWith(rival.Name, result.Message);
                    Assert.False(Do(world, new AnswerRival(rival.Number, answer)).Accepted); // Only one answer for each thing said.
                }
                rival.SulksUntil = default;
            }
        }
        Assert.All(friend.Rivals, rival => Assert.True(rival.Mood >= GameWorld.Friendly));
        Assert.All(foe.Rivals, rival => Assert.True(rival.Mood <= GameWorld.Cold));

        int[] joined = { 0, 0 };
        for (int side = 0; side < 2; side++)
        {
            GameWorld world = side == 0 ? friend : foe;
            foreach (Auction auction in world.Estate.Auctions)
            {
                Assert.Empty(world.RivalsAt(auction));
                if (!world.CanBidIn(world.PlayerPerson, world.Estate.CityOf(auction.Lot))) continue;
                Money bid = Money.Max(auction.Start, world.Estate.ValueOf(world.Estate.Find(auction.Lot)!));
                if (bid > Money.FromUnits(3_000_000) || !Do(world, new BidAtAuction(auction.Lot, bid)).Accepted) continue;
                joined[side] += world.RivalsAt(auction).Count;
                Assert.Equal(world.RivalsAt(auction), world.RivalsAt(auction));
            }
        }
        Assert.Equal(0, joined[0]);
        Assert.True(joined[1] > 0);
    }

    [Fact]
    public void Rivals_win_and_lose_auctions_against_the_player_and_never_touch_their_money()
    {
        GameWorld world = World(60_000_000, 3);
        Days(world, 180);
        foreach (Rival rival in world.Rivals) if (rival.Rich == 0) rival.Worth = Money.FromUnits(400_000_000);
        int won = 0, lost = 0;
        List<string> told = Days(world, 700, () =>
        {
            if (world.Today.Day != 2) return;
            foreach (Auction auction in world.Estate.Auctions)
            {
                Holding holding = world.Estate.Find(auction.Lot)!;
                if (!world.CanBidIn(world.PlayerPerson, world.Estate.CityOf(auction.Lot))) continue;
                Do(world, new BidAtAuction(auction.Lot, Money.Max(auction.Start, Estate.Rounded(world.Estate.ValueOf(holding) * Fix.Ratio(99, 100)))));
            }
            foreach (Rival rival in world.Rivals) rival.SulksUntil = default;
            won = Math.Max(won, world.Rivals.Sum(rival => rival.Won));
            lost = Math.Max(lost, world.Rivals.Sum(rival => rival.Lost));
        });
        Assert.True(won > 0, "Rivals never won.");
        Assert.True(lost > 0, "Rivals never lost.");
        Assert.NotEmpty(told);
        foreach (Rival rival in world.Rivals)
            foreach (RivalLot lot in rival.Lots)
            {
                Assert.Null(world.Estate.Find(lot.Lot)!.Owner);
                Assert.Same(rival, world.RivalAt(lot.Lot));
                Assert.True(world.Estate.ListingOf(world.Estate.Find(lot.Lot)!).Days >= 0);
            }
    }

    [Fact]
    public void A_rivals_building_can_be_bought_and_a_friend_asks_less()
    {
        GameWorld world = World(2_000_000_000);
        Days(world, 180);
        (Rival rival, RivalLot owned) = world.Rivals.SelectMany(item => item.Lots.Select(lot => (item, lot))).First(pair => world.CanBidIn(world.PlayerPerson, world.Estate.CityOf(pair.lot.Lot)));
        Holding holding = world.Estate.Find(owned.Lot)!;
        rival.Mood = 0;
        Money usual = world.Estate.ListingOf(holding).Asking;
        rival.Mood = GameWorld.Friendly;
        Money friendly = world.Estate.ListingOf(holding).Asking;
        rival.Mood = GameWorld.Cold;
        Money angry = world.Estate.ListingOf(holding).Asking;
        Assert.True(friendly < usual && usual < angry);
        rival.Mood = 0;
        CommandResult result = Do(world, new BuyLot(owned.Lot, usual, Money.Zero, 0, false));
        holding = world.Estate.Find(owned.Lot)!;
        Assert.True(holding.Owner == world.Player, result.Message);
        Assert.Null(world.RivalAt(owned.Lot));
        Assert.Equal(RivalCause.YouBoughtTheirs, rival.Remarks[^1].Cause);
    }

    [Fact]
    public void Leaving_a_rival_far_behind_ends_the_race_and_somebody_new_comes()
    {
        GameWorld world = World(60_000);
        Days(world, 100);
        Rival first = world.Rivals[0];
        SetCash(world, 10_000_000);
        List<string> told = Days(world, 300);
        Assert.Contains(told, text => text.StartsWith(first.Name + " gives up the race", StringComparison.Ordinal));
        PastRival past = world.PastRivals.First(item => item.Name == first.Name);
        Assert.True(past.Beaten);
        Assert.DoesNotContain(first, world.Rivals);
        Rival next = world.Rivals.First(rival => rival.Place == 0);
        Assert.True(world.WorthOf(next) * Fix.FromInt(5) > world.NetWorthOf(world.PlayerPerson));
        Assert.Contains(told, text => text.StartsWith(next.Name + ": ", StringComparison.Ordinal));
    }

    [Fact]
    public void Passing_a_rival_is_news_once()
    {
        GameWorld world = World(60_000);
        Days(world, 100);
        Rival rival = world.Rivals[0];
        Assert.True(rival.IsAhead);
        SetCash(world, (world.WorthOf(rival) * Fix.Ratio(115, 100)).Cents / 100);
        Days(world, 2);
        Assert.False(rival.IsAhead);
        Assert.Equal(RivalCause.YouPassed, rival.Remarks[^1].Cause);
        int said = rival.Remarks.Count;
        SetCash(world, (world.WorthOf(rival) * Fix.Ratio(80, 100)).Cents / 100);
        Days(world, 2);
        Assert.True(rival.IsAhead);
        Assert.Equal(said, rival.Remarks.Count(item => item.Cause != RivalCause.Milestone));
    }

    [Fact]
    public void Turned_off_there_are_none_and_turned_on_again_they_come_back()
    {
        GameWorld world = World(20_000_000);
        Days(world, 180);
        Assert.True(Do(world, new RaceRivals(false)).Accepted);
        Assert.False(Do(world, new RaceRivals(false)).Accepted);
        Assert.Empty(world.Rivals);
        Assert.Empty(Days(world, 400));
        Assert.Empty(world.Rivals);
        Assert.True(Do(world, new RaceRivals(true)).Accepted);
        Days(world, 40);
        Assert.NotEmpty(world.Rivals);
    }

    [Fact]
    public void The_rest_of_the_world_is_the_same_with_and_without_them()
    {
        GameWorld with = World(20_000_000), without = World(20_000_000);
        Do(without, new RaceRivals(false));
        Days(with, 150);
        Days(without, 150);
        Assert.NotEmpty(with.Rivals);
        Assert.Equal(Cash(without), Cash(with));
        Assert.Equal(without.NetWorthOf(without.PlayerPerson), with.NetWorthOf(with.PlayerPerson));
        Assert.Equal(without.RichList().Select(item => (item.Person.Name, item.Worth)), with.RichList().Select(item => (item.Person.Name, item.Worth)));
    }

    [Fact]
    public async Task One_who_just_left_the_rich_list_can_still_be_looked_at()
    {
        var game = new LocalGameService(3, TestPack.Modern, new RunRules { StartingCash = Money.FromUnits(5_000_000_000), Surprises = false });
        while ((await game.GetRivalsAsync()).All.All(item => item.Rich == 0))
        {
            Assert.True(game.World.Today.Year < 2030, "Nobody from the rich list came.");
            game.Pass(24 * 10);
        }
        RivalView before = (await game.GetRivalsAsync()).All.First(item => item.Rich != 0);
        Assert.InRange(before.Place, 1, 200);
        // Somebody new with more money takes the last place in the middle of a month.
        var people = (List<RichPerson>)typeof(GameWorld).GetField("_rich", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(game.World)!;
        Assert.Equal(1, people.RemoveAll(person => person.Number == before.Rich));
        RivalView after = (await game.GetRivalsAsync()).All.First(item => item.Number == before.Number);
        Assert.Equal(0, after.Place);
        Assert.True(after.Worth > Money.FromUnits(1_000_000_000), after.Worth.Said);
    }

    [Fact]
    public async Task Saved_and_opened_again_rivals_go_on_as_before()
    {
        var game = new LocalGameService(5, TestPack.Modern, new RunRules { StartingCash = Money.FromUnits(20_000_000) });
        game.Pass(24 * 150);
        RivalsView before = await game.GetRivalsAsync();
        Assert.True(before.On && before.All.Count == 3);
        for (int day = 0; day < 60 && !before.All.Exists(rival => rival.Remarks[0].CanAnswer); day++)
        {
            game.Pass(24);
            before = await game.GetRivalsAsync();
        }
        NewsItem news = (await game.GetNewsAsync(NewsGroup.You)).First(item => item.Topic == NoticeTopic.Rival);
        Assert.Contains(before.All, rival => rival.Number.ToString() == news.Company);
        Assert.True((await game.SubmitAsync(new AnswerRival(before.All.First(rival => rival.Remarks[0].CanAnswer).Number, RivalAnswer.Tease))).Accepted);
        var again = LocalGameService.Open(SaveFile.FromBytes(game.Save("phone", 1).ToBytes()), TestPack.Modern);
        game.Pass(24 * 90);
        again.Pass(24 * 90);
        Assert.Equal(game.World.StateHash(), again.World.StateHash());
        string Told(RivalsView view) => string.Join("\n", view.All.Select(rival => rival.Name + rival.Worth + rival.Mood + string.Join("|", rival.Remarks.Select(item => item.Text + item.Reply)) + string.Join("|", rival.Lots.Select(lot => lot.Sign))));
        Assert.Equal(Told(await game.GetRivalsAsync()), Told(await again.GetRivalsAsync()));
    }

    [Fact]
    public async Task Their_name_stands_on_the_roof_in_silver()
    {
        var game = new LocalGameService(5, TestPack.Modern, new RunRules { StartingCash = Money.FromUnits(20_000_000) });
        game.Pass(24 * 150);
        Rival rival = game.World.Rivals[2];
        Assert.NotEqual(0, rival.Rich);
        Holding tower = Enumerable.Range(0, game.World.Estate.Map.Neighborhoods.Count).SelectMany(n => game.World.Estate.Lots.In(n)).Select(lot => game.World.Estate.Of(lot))
            .First(lot => lot.Owner == null && game.World.RivalAt(lot.Lot) == null && game.World.Estate.KindOf(lot)?.Id == "office_tower");
        rival.Lots.Add(new RivalLot(tower.Lot, game.World.Today));
        LotView view = (await game.GetLotAsync(tower.Lot))!;
        Assert.Equal((rival.Name, rival.Number, rival.Name), (view.Quote.Rival, view.Quote.RivalNumber, view.Owner));
        Assert.Equal(rival.LastName.ToUpperInvariant(), view.Quote.Sign);
        TownView town = (await game.GetTownAsync(view.TownIndex))!;
        town.Casinos.Clear(); // Their names are in gold too.
        MapScene scene = CityMap.Town(town, Sky.Plain, MapLayer.Price, -1, 0, false, lot => PageButton.Do("Look", lot.Number.ToString(), () => ""), out _, out _);
        List<string> letters = scene.Sprites.Select(sprite => sprite.Name).Where(name => name.StartsWith("silverletter/", StringComparison.Ordinal)).ToList();
        Assert.True(letters.Count >= rival.LastName.Length);
        Assert.DoesNotContain(scene.Sprites, sprite => sprite.Name.StartsWith("letter/", StringComparison.Ordinal));
        Assert.All(letters, name => Assert.True(File.Exists(Path.Combine(PulseTests.Repository, "app", "Unity", "Assets", "Resources", "Art", name + ".png")), name));
    }

    [Fact]
    public void Every_family_name_can_be_written_in_silver()
    {
        foreach (string name in Settings.Rich!.LastNames)
            for (int turn = 0; turn < 4; turn++)
            {
                List<CityCoats.Letter> letters = CityCoats.Write(name.ToUpperInvariant(), "office_tower-0", turn).ToList();
                Assert.Equal(name.Count(c => c != ' '), letters.Count);
                Assert.All(letters, letter => Assert.True(File.Exists(Path.Combine(PulseTests.Repository, "app", "Unity", "Assets", "Resources", "Art", "silver" + letter.Picture + ".png")), name + ": " + letter.Picture));
            }
    }
}
