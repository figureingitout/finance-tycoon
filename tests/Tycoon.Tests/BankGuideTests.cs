using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>The walkthrough on running a bank, and the page of an own bank.</summary>
public sealed class BankGuideTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "tycoon-" + Guid.NewGuid().ToString("N"));
    private readonly DeviceSettings _settings = new();
    private readonly GameSession _session;
    private readonly AppScreens _app;

    public BankGuideTests()
    {
        _session = new GameSession(TestPack.Modern, new SaveStore(Path.Combine(_folder, "saves")), "phone", () => 1_000_000, Path.Combine(_folder, "shared"));
        _app = new AppScreens(_session, _settings, PageTests.Guide, new AppTools());
        _session.Start(7, RunRules.WealthTarget(Money.FromUnits(1_000_000_000_000)));
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private GameWorld World => _session.Game!.World;

    private async Task<Page> Here(string place = "")
    {
        if (place.Length > 0)
        {
            await _app.BuildAsync();
            _app.Show(place);
        }
        return (await _app.BuildAsync()).Page;
    }

    private async Task Press(string label)
    {
        PageButton button = (await Here()).AllButtons().First(item => item.Label == label);
        await button.Run();
    }

    private static RowItem Row(Page page, string key) => page.Items.OfType<RowItem>().Single(item => item.Key == key);

    private async Task<int> BuyBank()
    {
        BankQuote cheap = (await _session.Game!.GetBanksAsync()).Others.Where(bank => bank.Wanted > Money.Zero).MinBy(bank => bank.Wanted.Cents)!;
        World.Submit(World.CentralBank, World.Actors.LastNumber(World.CentralBank) + 1, new TransferMoney(World.MoneyIssuer, World.PlayerCash, cheap.Wanted * Fix.FromInt(3)));
        Assert.True((await _session.Game.SubmitAsync(new ApplyToBuyBank(cheap.Number, cheap.Wanted))).Accepted);
        Assert.True(World.Submit(World.GameOwner, World.Actors.LastNumber(World.GameOwner) + 1, new OwnerAction(OwnerReason.Test, new DecideBankApplication(World.Banks.Applications[^1].Number, true))).Accepted);
        return cheap.Number;
    }

    /// <summary>Every one of the 2,187 ways through it makes sense, and none is better than the one it calls the best.</summary>
    [Fact]
    public void No_answers_beat_the_best_ones()
    {
        Fix needed = Fix.Ratio(115, 1000);
        Money best = PracticeBank.AtBest(needed).Gain;
        Assert.True(best > Money.FromUnits(3_000_000));
        int ways = (int)Math.Pow(PracticeBank.Choices, PracticeBank.Questions);
        for (int way = 0; way < ways; way++)
        {
            int[] answers = new int[PracticeBank.Questions];
            for (int i = 0, rest = way; i < answers.Length; i++, rest /= PracticeBank.Choices) answers[i] = rest % PracticeBank.Choices;
            for (int known = 0; known <= answers.Length; known++)
            {
                var bank = new PracticeBank(answers.Select((answer, i) => i < known ? answer : -1).ToArray(), needed);
                Assert.Equal(bank.Loans + bank.BondsNow + bank.Cash, bank.Savings + bank.Own);
                Assert.True(bank.BondsNow >= Money.Zero && bank.Own > Money.Zero, string.Join(" ", answers) + " after " + known);
                if (known < answers.Length) continue;
                Assert.True(bank.Gain <= best, string.Join(" ", answers) + " brings " + bank.Gain);
                Assert.True(bank.Own >= bank.Needed);
            }
        }

        // One wrong answer is always worse than none.
        for (int question = 0; question < PracticeBank.Questions; question++)
        {
            for (int choice = 0; choice < PracticeBank.Choices; choice++)
            {
                if (PracticeBank.IsBest(question, choice)) continue;
                int[] answers = Enumerable.Range(0, PracticeBank.Questions).Select(i => Enumerable.Range(0, PracticeBank.Choices).Single(c => PracticeBank.IsBest(i, c))).ToArray();
                answers[question] = choice;
                Assert.True(new PracticeBank(answers, needed).Gain <= best);
            }
        }
    }

    [Fact]
    public async Task The_walkthrough_can_be_played_to_its_end_and_changes_nothing()
    {
        Assert.Contains((await Here("banks")).Items, item => item.Key == "bankguide" && item is CardItem);
        Money before = World.GetAccount(World.PlayerCash).Balance;
        await Press("Start");
        for (int part = 0; part < PracticeBank.Questions; part++)
        {
            Page page = await Here();
            Assert.Equal("bankguide:" + part, page.Subject);
            Assert.DoesNotContain(page.Items, item => item.Key == "outcome");
            Assert.Contains(page.Footer, button => button.Label == "Skip");
            for (int choice = 0; choice < PracticeBank.Choices; choice++)
            {
                await Row(await Here(), "choice " + choice).Tap!.Run();
                page = await Here();
                Assert.True(Row(page, "choice " + choice).Chosen);
                Assert.Equal(PracticeBank.IsBest(part, choice) ? CardKind.Step : CardKind.Alert, page.Items.OfType<CardItem>().Single(item => item.Key == "outcome").Kind);
            }
            Assert.True(_session.Game!.ReadsSlowly);
            await Press("Next");
        }
        Page end = await Here();
        Assert.Contains("2 of 7", end.Items.OfType<HeroItem>().Single().Change);
        Assert.Equal(before, World.GetAccount(World.PlayerCash).Balance);

        // From now on there is only a quiet way back to it.
        Page banks = await Here("banks");
        Assert.Contains(banks.Items, item => item.Key == "bankguide" && item is RowItem);
        Assert.False(_session.Game!.ReadsSlowly);
    }

    [Fact]
    public async Task Skipped_questions_wait_at_the_end()
    {
        await Here("bankguide:0");
        await Row(await Here(), "choice 1").Tap!.Run();
        await Press("Next");
        for (int part = 1; part < PracticeBank.Questions; part++) await Press("Skip");
        Page end = await Here();
        Assert.Equal(PracticeBank.Questions - 1, end.Items.OfType<RowItem>().Count());
        Assert.False(_settings.HasSeenTip("bankguide"));
        await Row(end, "part 3").Tap!.Run();
        Assert.Equal("bankguide:3", (await Here()).Subject);

        // Whoever stops in the middle goes on where they stopped.
        Assert.Contains("who gets a loan", (await Here("banks")).Items.OfType<CardItem>().Single(item => item.Key == "bankguide").Detail);
        await Press("Go on");
        Assert.Equal("bankguide:1", (await Here()).Subject);
        await Here("banks");
        await Press("Not now");
        Assert.DoesNotContain((await Here()).Items, item => item.Key == "bankguide" && item is CardItem);
    }

    [Fact]
    public async Task The_page_of_an_own_bank_has_one_choice_and_plain_words()
    {
        int number = await BuyBank();
        Page page = await Here("bank:" + number);
        Assert.True(Row(page, "style own").Chosen);
        foreach (string word in new[] { "apital", "atio", "buffer", "stress", "asset" }) Assert.DoesNotContain(page.Items.Where(item => item.Key != "bankguide"), item => item.Words.Contains(word));
        await Row(page, "style balanced").Tap!.Run();
        Bank bank = World.Banks.Find(number)!;
        Assert.Equal(BankStyle.Balanced, bank.Style);

        page = await Here();
        Assert.True(Row(page, "style balanced").Chosen);
        Assert.DoesNotContain(page.Items, item => item.Key == "style own");
        var asks = page.Items.OfType<ToggleItem>().Single(item => item.Key == "asks");
        Assert.False(asks.On);
        await asks.Tap.Run();
        Assert.Equal((BankStyle.Balanced, PlanControl.Asks), (bank.Style, bank.Control));

        await Press("Advanced");
        page = await Here();
        Assert.Equal("bankadvanced", page.Screen);
        foreach (string key in new[] { "bankplan", "bankbranches", "bankrules", "capital", "bonds", "own" }) Assert.NotNull(Row(page, key));
    }
}
