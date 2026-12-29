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

/// <summary>Net worth by day, news, the trade journal, what is coming up and the summary of time away.</summary>
public class RecordTests
{
    private static LocalGameService Rich(ulong seed = 3, bool margin = false)
    {
        var game = new LocalGameService(seed, TestPack.Modern, new RunRules { Surprises = false });
        GameWorld world = game.World;
        world.Submit(world.CentralBank, 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(200_000)));
        Do(game, new OpenBrokerage(Money.FromUnits(100_000)));
        if (margin) Do(game, new SetMargin(true));
        return game;
    }

    private static void Do(LocalGameService game, Command command)
    {
        CommandResult result = game.SubmitAsync(command).AsTask().Result;
        Assert.True(result.Accepted, result.Message);
    }

    /// <summary>Goes on to eleven in the morning of a weekday, at least this many days ahead.</summary>
    private static void Wait(LocalGameService game, int days)
    {
        GameDate from = game.World.Today.AddDays(days);
        while (game.World.Today < from || game.World.Today.IsWeekend || game.World.Hour != 11) game.Step();
    }

    /// <summary>One of the shares that ordinary people can buy.</summary>
    private static string Company(LocalGameService game, int index) => game.World.Companies.Companies.Where(c => c.Settings.Price is > 100_000 and < 8_000_000).ElementAt(index).Settings.Id;
    private static void Market(LocalGameService game, int index, TradeSide side, long shares) =>
        Do(game, new PlaceOrder(Company(game, index), side, TradeType.Market, shares, 0, false));

    [Fact]
    public async Task Net_worth_is_kept_for_every_day_and_every_month()
    {
        LocalGameService game = Rich();
        var expected = new List<(GameDate Date, Money Worth)>();
        for (int i = 0; i < 70 * GameClock.TicksPerDay; i++)
        {
            game.Step();
            if (game.World.Hour == 0) expected.Add((game.World.Today, game.World.NetWorthOf(game.World.PlayerPerson)));
        }
        WorthView worth = await game.GetWorthAsync();
        Assert.Equal(expected, worth.Days.Skip(1).Select(p => (p.Date, p.Worth)));
        Assert.Equal(new[] { "2027-01-01", "2027-02-01", "2027-03-01" }, worth.Months.Select(p => p.Date.ToString()));
        Assert.Equal(expected.Single(p => p.Date == GameDate.Of(2027, 3, 1)).Worth, worth.MonthStart);
        Assert.Equal(game.World.NetWorthOf(game.World.PlayerPerson), worth.Now);

        for (int i = 0; i < 6; i++) game.SkipToNextQuarter();
        worth = await game.GetWorthAsync();
        Assert.Equal(400, worth.Days.Count);
        Assert.Equal(GameDate.Of(2027, 1, 1), worth.Since);
    }

    [Fact]
    public async Task The_journal_matches_sales_with_the_oldest_purchases()
    {
        LocalGameService game = Rich();
        Wait(game, 0);
        Market(game, 5, TradeSide.Buy, 10);
        await game.NoteNewestOrderAsync(TradeReason.LooksCheap, "Low price for what it earns");
        long index1 = game.World.Index.Value;
        GameDate bought = game.World.Today;
        Wait(game, 30);
        Market(game, 5, TradeSide.Buy, 10);
        await game.NoteNewestOrderAsync(TradeReason.Growing, "");
        Wait(game, 30);
        Market(game, 5, TradeSide.Sell, 15);
        long index2 = game.World.Index.Value;
        GameDate sold = game.World.Today;

        JournalView journal = await game.GetJournalAsync();
        Assert.Equal(new[] { TradeSide.Sell, TradeSide.Buy, TradeSide.Buy }, journal.Entries.Select(e => e.Side));
        JournalEntry sale = journal.Entries[0], second = journal.Entries[1], first = journal.Entries[2];

        // Fifteen shares close all ten of the first purchase and half of the second.
        Money cost = first.Value + Money.FromCents(second.Value.Cents / 2);
        Assert.InRange(sale.Gain.Cents - (sale.Value - cost).Cents, -1, 1);
        Assert.True(sale.HasResult);
        Assert.Equal((double)(sale.Gain.Cents / (decimal)cost.Cents), (double)sale.Return.ToDecimal(), 5);
        Assert.Equal((int)(sold.DayNumber - bought.DayNumber), sale.DaysHeld);
        Assert.Equal((TradeReason.LooksCheap, "Low price for what it earns"), (sale.OpenedFor, sale.OpenedNote));
        Assert.True(sale.HasMarket);
        Assert.Equal((double)((index2 - index1) / (decimal)index1), (double)sale.Market.ToDecimal(), 6);

        // The other half of the second purchase is what the next sale closes.
        Wait(game, 5);
        Market(game, 5, TradeSide.Sell, 5);
        sale = (await game.GetJournalAsync()).Entries[0];
        Assert.Equal((TradeReason.Growing, 35), (sale.OpenedFor, sale.DaysHeld / 35 * 35));
    }

    [Fact]
    public async Task The_journal_understands_short_sales_and_splits()
    {
        LocalGameService game = Rich(3, true);
        Wait(game, 0);
        Market(game, 6, TradeSide.Short, 10);
        Wait(game, 10);
        Market(game, 6, TradeSide.Cover, 10);
        JournalView journal = await game.GetJournalAsync();
        JournalEntry cover = journal.Entries[0], opening = journal.Entries[1];
        Assert.InRange(cover.Gain.Cents - (opening.Value - cover.Value).Cents, -1, 1);
        Assert.True(cover.HasResult);
        Assert.Equal((double)(cover.Gain.Cents / (decimal)opening.Value.Cents), (double)cover.Return.ToDecimal(), 5);

        Market(game, 7, TradeSide.Buy, 10);
        long price = game.World.Exchange.Listings[7].Last;
        game.World.Exchange.Split(7, 4);
        game.World.Broker.RecordSplit(7, 4);
        game.World.Companies.RecordSplit(game.World.Companies.At(7)!, 4);
        game.World.Index.Split(7, 4);
        Wait(game, 1);
        Market(game, 7, TradeSide.Sell, 40);
        JournalEntry sale = (await game.GetJournalAsync()).Entries[0];
        Assert.True(sale.HasResult);
        Assert.InRange(sale.Price, price / 4 * 9 / 10, price / 4 * 11 / 10);
        Assert.InRange(sale.Return.ToDecimal(), -0.1m, 0.1m);
    }

    [Fact]
    public async Task A_sale_of_shares_bought_before_the_history_starts_has_no_made_up_result()
    {
        LocalGameService game = Rich();
        Wait(game, 0);
        Market(game, 5, TradeSide.Buy, 10);
        game.World.PlayerBroker!.History.Clear();
        Market(game, 5, TradeSide.Sell, 10);
        JournalEntry sale = Assert.Single((await game.GetJournalAsync()).Entries);
        Assert.False(sale.HasResult);
        Assert.False(sale.HasMarket);
    }

    [Fact]
    public async Task Notes_and_news_are_saved_without_changing_the_fingerprint()
    {
        LocalGameService game = Rich();
        Do(game, new ApplyForJob("office_clerk"));
        Wait(game, 0);
        Market(game, 5, TradeSide.Buy, 10);
        ulong before = game.World.StateHash();
        string trade = (await game.GetJournalAsync()).Entries[0].Id;
        Assert.True(await game.NoteTradeAsync(trade, TradeReason.LongTerm, new string('x', 1_000)));
        Assert.False(await game.NoteTradeAsync("nothing", TradeReason.LongTerm, ""));
        Do(game, new PlaceOrder(Company(game, 8), TradeSide.Buy, TradeType.Limit, 1, 100, true));
        await game.NoteNewestOrderAsync(TradeReason.News, "waiting");
        Assert.NotEqual(before, game.World.StateHash()); // The order counts, the notes do not.
        before = game.World.StateHash();
        await game.NoteNewestOrderAsync(TradeReason.News, "still waiting");
        Assert.Equal(before, game.World.StateHash());
        game.SkipToNextQuarter();

        LocalGameService back = LocalGameService.Open(SaveFile.FromBytes(game.Save("phone", 1).ToBytes()), TestPack.Modern);
        JournalEntry entry = (await back.GetJournalAsync()).Entries.Single(e => e.Id == trade);
        Assert.Equal((TradeReason.LongTerm, TradeNote.LongestText), (entry.Reason, entry.Note.Length));
        foreach (NewsGroup group in Enum.GetValues<NewsGroup>())
        {
            IReadOnlyList<NewsItem> was = await game.GetNewsAsync(group), now = await back.GetNewsAsync(group);
            Assert.NotEmpty(was);
            Assert.Equal(was.Select(Line), now.Select(Line));
            Assert.Equal(was.OrderByDescending(n => n.Date.DayNumber).Select(n => n.Date), was.Select(n => n.Date));
        }
        Assert.Equal((await game.GetWorthAsync()).Days, (await back.GetWorthAsync()).Days);

        static string Line(NewsItem n) => n.Date + "|" + n.Kind + "|" + n.Topic + "|" + n.Company + "|" + n.Text + "|" + n.Amount;
    }

    [Fact]
    public async Task What_is_coming_up_really_happens_on_those_days()
    {
        LocalGameService game = Rich();
        game.SkipToNextQuarter();
        Do(game, new ApplyForJob("office_clerk"));
        Do(game, new ChooseLiving("housing", "studio"));
        Wait(game, 0);
        for (int i = 0; i < 12; i++) Market(game, i, TradeSide.Buy, 5);
        Wait(game, 25);
        IReadOnlyList<ComingUpView> items = await game.GetComingUpAsync();
        Assert.NotEmpty(items);
        Assert.Equal(items.OrderBy(i => i.Date.DayNumber).Select(i => i.Date), items.Select(i => i.Date));
        Assert.All(items, i => Assert.InRange(i.Date.DayNumber - game.World.Today.DayNumber, 0, ComingUpReader.DaysAhead));

        var happened = new List<NewsItem>();
        for (int i = 0; i < (ComingUpReader.DaysAhead + 1) * GameClock.TicksPerDay; i++) happened.AddRange(game.Step());
        foreach (ComingUpView item in items)
        {
            if (item.Text.EndsWith(" results", StringComparison.Ordinal))
                Assert.Contains(happened, n => n.Date == item.Date && n.Company == item.Company && n.Text.Contains(" earns ", StringComparison.Ordinal));
            else if (item.Topic == NoticeTopic.Dividends)
                Assert.Contains(happened, n => n.Date == item.Date && n.Company == item.Company && n.Topic == NoticeTopic.Dividends && n.Amount == item.Amount);
            else if (item.Topic == NoticeTopic.Living)
                Assert.Contains(happened, n => n.Date == item.Date && n.Text == item.Text + " paid." && Math.Abs(n.Amount.Cents - item.Amount.Cents) <= item.Amount.Cents / 50);
        }
        Assert.Contains(items, i => i.Text.EndsWith(" results", StringComparison.Ordinal));
        Assert.Contains(items, i => i.Topic == NoticeTopic.Dividends);
        Assert.Contains(items, i => i.Topic == NoticeTopic.Living);
    }

    [Fact]
    public void The_next_results_day_is_never_in_the_past()
    {
        LocalGameService game = Rich();
        var promised = new GameDate[1_000];
        int kept = 0;
        for (int i = 0; i < 400 * GameClock.TicksPerDay; i++)
        {
            foreach (NewsItem item in game.Step())
            {
                if (!item.Text.Contains(" earns ", StringComparison.Ordinal)) continue;
                Company? about = game.World.Companies.Find(item.Company);
                if (about == null) continue;
                Assert.Equal(promised[about.Listing], item.Date);
                kept++;
            }
            if (game.World.Hour != 12 && game.World.Hour != 23) continue;
            foreach (Company listed in game.World.Companies.Companies)
            {
                int c = listed.Listing;
                promised[c] = game.World.Companies.NextResultsDay(listed, game.World.Today);

                // At noon, half of the companies still have the evening of the same day.
                Assert.True(promised[c] > game.World.Today || (promised[c] == game.World.Today && game.World.Hour == 12));
            }
        }
        Assert.True(kept > 170);
    }

    [Fact]
    public void A_skip_sums_up_what_happened_and_can_stop_when_needed()
    {
        LocalGameService game = Rich();
        game.SkipToNextQuarter();
        Wait(game, 0);
        for (int i = 0; i < 12; i++) Market(game, i, TradeSide.Buy, 5);
        Money before = game.World.NetWorthOf(game.World.PlayerPerson);
        AwayReport report = game.SkipToNextQuarter(true);
        Assert.False(report.StoppedEarly);
        Assert.Equal(GameDate.Of(2027, 7, 1), report.To);
        Assert.Equal((before, game.World.NetWorthOf(game.World.PlayerPerson)), (report.NetWorthBefore, report.NetWorthAfter));
        Assert.Equal(game.World.PlayerBroker!.DividendsPaid, report.Yours.Where(n => n.Topic == NoticeTopic.Dividends).Aggregate(Money.Zero, (sum, n) => sum + n.Amount));
        Assert.Contains(report.News, n => n.Text.Contains(" earns ", StringComparison.Ordinal));
        string[] held = Enumerable.Range(0, 12).Select(i => Company(game, i)).ToArray();
        Assert.All(report.News, n => Assert.True(n.Group == NewsGroup.Economy || held.Contains(n.Company)));

        var broke = new LocalGameService(5, TestPack.Modern, new RunRules { Surprises = false });
        Do(broke, new TransferMoney(broke.World.PlayerCash, broke.World.MoneyIssuer, Money.FromUnits(400)));
        report = broke.SkipToNextQuarter(true);
        Assert.True(report.StoppedEarly);
        Assert.Equal(GameDate.Of(2027, 1, 4), report.To);
    }
}
