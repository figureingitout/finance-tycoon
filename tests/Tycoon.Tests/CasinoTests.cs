using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Life;
using Tycoon.Sim.Tax;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Playing in casinos, and owning them.</summary>
public sealed class CasinoTests
{
    private GameWorld _world = TestPack.NewQuietWorld(5, new RunRules { Surprises = false, StartingCash = Money.FromUnits(2_000_000_000) });

    private static CasinoSettings Pack => TestPack.Modern.Settings.Casinos!;
    private Person Me => _world.PlayerPerson;
    private CasinoGuest Guest => _world.GuestOf(_world.Player)!;
    private TaxYear Year => _world.Taxes.FileOf(_world.Player).Year;
    private Money Cash => _world.GetAccount(_world.PlayerCash).Balance;
    private static Money Dollars(long amount) => Money.FromUnits(amount);

    private CommandResult Do(Command command) => _world.Submit(_world.Player, _world.Actors.LastNumber(_world.Player) + 1, command);

    private string Ok(Command command)
    {
        CommandResult result = Do(command);
        Assert.True(result.Accepted, command.Kind + ": " + result.Message);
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

    /// <summary>What a book on blackjack would do with the hand on turn.</summary>
    private static BlackjackMove Best(GameWorld world, CasinoGuest guest)
    {
        BlackjackHand hand = guest.Hands[guest.Turn];
        int total = Blackjack.Total(hand.Cards, out bool soft), up = Blackjack.PointsOf(guest.Dealer[0]);
        if (up == 1) up = 11;
        bool doubles = world.CanDouble(guest);
        if (world.CanSplit(guest))
        {
            int pair = Blackjack.PointsOf(hand.Cards[0]);
            if (pair == 1 || pair == 8 || (pair == 9 && up != 7 && up < 10) || ((pair == 2 || pair == 3 || pair == 7) && up <= 7) || (pair == 6 && up <= 6) || (pair == 4 && up is 5 or 6 && pair == 4)) return BlackjackMove.Split;
        }
        if (soft)
        {
            if (doubles && ((total == 18 && up is >= 3 and <= 6) || (total == 17 && up is >= 3 and <= 6) || (total is 15 or 16 && up is >= 4 and <= 6) || (total is 13 or 14 && up is 5 or 6 && total <= 14))) return BlackjackMove.Double;
            return total >= 19 || (total == 18 && up <= 8) ? BlackjackMove.Stand : BlackjackMove.Hit;
        }
        if (doubles && ((total == 11 && up <= 10) || (total == 10 && up <= 9) || (total == 9 && up is >= 3 and <= 6))) return BlackjackMove.Double;
        if (total >= 17) return BlackjackMove.Stand;
        if (total >= 13) return up <= 6 ? BlackjackMove.Stand : BlackjackMove.Hit;
        return total == 12 && up is >= 4 and <= 6 ? BlackjackMove.Stand : BlackjackMove.Hit;
    }

    private void PlayOut()
    {
        while (Guest.IsPlaying) Ok(new PlayBlackjack(Best(_world, Guest)));
    }

    [Fact]
    public void The_house_wins_at_blackjack_even_against_somebody_who_never_makes_a_mistake()
    {
        Ok(new VisitCasino("brass_magpie"));
        int hands = int.Parse(Environment.GetEnvironmentVariable("BLACKJACK_HANDS") ?? "60000");
        for (int i = 0; i < hands; i++)
        {
            Ok(new DealBlackjack(Dollars(100)));
            PlayOut();
        }
        double edge = -(double)Guest.Ever.Cents / (hands * 10_000.0), error = 1.15 / Math.Sqrt(hands);
        Console.WriteLine($"Blackjack keeps {edge:P3} of the first bet, give or take {error:P3}");
        Assert.InRange(edge, 0.005 - 4 * error, 0.005 + 4 * error);
        Assert.Equal(Money.Zero, _world.LedgerSum());
    }

    [Fact]
    public void Every_bet_on_the_wheel_keeps_the_same_part_except_none_is_ever_fair()
    {
        Assert.Equal(Enumerable.Range(0, Roulette.Pockets), Roulette.Wheel.OrderBy(pocket => pocket));
        Assert.Equal(18, Enumerable.Range(0, Roulette.Pockets).Count(Roulette.IsRed));
        foreach (RouletteSpot spot in Enum.GetValues<RouletteSpot>())
            foreach (int which in Enumerable.Range(0, Roulette.Pockets).Where(which => Roulette.Exists(spot, which)))
            {
                int covered = Enumerable.Range(0, Roulette.Pockets).Count(pocket => Roulette.Covers(spot, which, pocket));

                // 36 of 38 dollars come back, whatever it is.
                Assert.Equal(36, covered * (1 + Roulette.Pays(spot)));
            }
        Assert.Equal(Fix.Ratio(2, 38), Roulette.Edge);
    }

    [Fact]
    public void Slot_machines_give_back_what_the_page_says()
    {
        Assert.InRange((double)Pack.SlotReturn.Raw / Fix.Scale, 0.90, 0.93);
        Ok(new VisitCasino("brass_magpie"));
        for (int i = 0; i < 60_000; i++) Ok(new PullSlots(Dollars(10)));
        double back = 1 + (double)Guest.Ever.Cents / Guest.Bet.Cents;
        Assert.InRange(back, 0.75, 1.1);
        Assert.Equal(Money.Zero, _world.LedgerSum());
    }

    [Fact]
    public void Hands_are_counted_and_paid_as_the_rules_say()
    {
        Assert.Equal(21, Blackjack.Total(new List<int> { 0, 12 }));
        Assert.Equal(12, Blackjack.Total(new List<int> { 0, 13 }));
        Assert.Equal(21, Blackjack.Total(new List<int> { 0, 9, 22 }));
        Assert.True(Blackjack.IsNatural(new List<int> { 52, 62 }));
        Assert.False(Blackjack.IsNatural(new List<int> { 6, 19, 32 }));
        Ok(new VisitCasino("brass_magpie"));
        bool natural = false, split = false, doubled = false, pushed = false, over = false;
        for (int i = 0; i < 3_000; i++)
        {
            Money before = Cash;
            Ok(new DealBlackjack(Dollars(15)));
            if (Guest.IsPlaying)
            {
                Assert.Equal(before - Dollars(15), Cash);
                Assert.Equal(2, Guest.Dealer.Count);
                No(new DealBlackjack(Dollars(15)));
                No(new LeaveCasino());
                No(new PullSlots(Dollars(15)));
                if (!_world.CanSplit(Guest)) No(new PlayBlackjack(BlackjackMove.Split));
                else if (i % 2 == 0)
                {
                    Ok(new PlayBlackjack(BlackjackMove.Split));
                    split = true;
                    if (Guest.IsPlaying) No(new PlayBlackjack(BlackjackMove.Split));
                }
            }
            while (Guest.IsPlaying)
            {
                // Sometimes a foolish player.
                BlackjackMove move = i % 7 == 0 ? BlackjackMove.Hit : Best(_world, Guest);
                if (move == BlackjackMove.Split) move = BlackjackMove.Stand;
                doubled |= move == BlackjackMove.Double;
                Ok(new PlayBlackjack(move));
            }
            var cards = Guest.Hands.SelectMany(hand => hand.Cards).Concat(Guest.Dealer).ToList();
            Assert.Equal(cards.Count, cards.Distinct().Count());
            int dealer = Blackjack.Total(Guest.Dealer);
            Money paid = Money.Zero;
            foreach (BlackjackHand hand in Guest.Hands)
            {
                int own = Blackjack.Total(hand.Cards);
                if (own > 21) { over = true; Assert.Equal(Money.Zero, hand.Paid); }
                else if (Guest.Hands.Count == 1 && Blackjack.IsNatural(hand.Cards) && !Blackjack.IsNatural(Guest.Dealer)) { natural = true; Assert.Equal(Money.FromCents(3_750), hand.Paid); }
                else if (dealer <= 21 && own < dealer) Assert.Equal(Money.Zero, hand.Paid);
                else if (own == dealer && !Blackjack.IsNatural(Guest.Dealer)) { pushed = true; Assert.Equal(hand.Stake, hand.Paid); }
                else if (own > dealer || dealer > 21) Assert.Equal(hand.Stake + hand.Stake, hand.Paid);
                paid += hand.Paid;
            }
            if (Guest.Hands.Any(hand => Blackjack.Total(hand.Cards) <= 21) && !(Guest.Hands.Count == 1 && Blackjack.IsNatural(Guest.Hands[0].Cards))) Assert.True(dealer >= 17);
            Assert.Equal(before - Guest.Staked + paid, Cash);
        }
        Assert.True(natural && split && doubled && pushed && over);
    }

    [Fact]
    public void A_visit_has_rules_and_can_begin_again_at_once()
    {
        No(new DealBlackjack(Dollars(10)));
        No(new LeaveCasino());
        No(new VisitCasino("nowhere"));
        No(new VisitCasino("", 3));
        Ok(new VisitCasino("midnight_orchard"));
        No(new VisitCasino("brass_magpie"));
        (Money lowest, Money highest) = _world.BetsFor(Guest);
        No(new DealBlackjack(lowest - Dollars(1)));
        No(new DealBlackjack(highest + Dollars(1)));
        No(new DealBlackjack(lowest + Money.FromCents(1)));
        No(new DealBlackjack(-lowest));
        No(new SpinRoulette());
        No(new SpinRoulette(new RouletteBet(RouletteSpot.Red, 1, lowest)));
        No(new SpinRoulette(new RouletteBet(RouletteSpot.Number, 38, lowest)));
        No(new SpinRoulette(new RouletteBet((RouletteSpot)77, 0, lowest)));
        No(new SpinRoulette(new RouletteBet(RouletteSpot.Red, 0, Money.FromCents(long.MaxValue / 100 * 100)), new RouletteBet(RouletteSpot.Black, 0, Money.FromCents(long.MaxValue / 100 * 100))));
        No(new SpinRoulette(new RouletteBet(RouletteSpot.Red, 0, lowest), new RouletteBet(RouletteSpot.Black, 0, -lowest)));
        No(new SpinRoulette(Enumerable.Repeat(new RouletteBet(RouletteSpot.Red, 0, lowest), 13).ToArray()));
        No(new PullSlots(_world.HighestPull(Guest) + Dollars(1)));
        No(new PlayBlackjack(BlackjackMove.Hit));
        Assert.Contains("ball", Ok(new SpinRoulette(new RouletteBet(RouletteSpot.Red, 0, lowest), new RouletteBet(RouletteSpot.Number, 37, lowest))));
        Ok(new PullSlots(lowest));
        Ok(new LeaveCasino());
        for (int i = 0; i < 5; i++)
        {
            Ok(new VisitCasino("brass_magpie"));
            Ok(new LeaveCasino());
        }
        Assert.Equal(6, Guest.Visits);
    }

    [Fact]
    public void Only_grown_and_rich_guests_get_into_the_quiet_rooms()
    {
        _world = TestPack.NewQuietWorld(5, new RunRules { Surprises = false, StartingCash = Dollars(20_000) });
        Assert.Contains("only lets in", No(new VisitCasino("marigold_court")));
        Ok(new VisitCasino("brass_magpie"));
        Assert.True(Me.AgeOn(_world.Today) >= Pack.Youngest && Pack.Youngest >= 18);
    }

    /// <summary>A guest of the casino without a limit who has this much in the bank.</summary>
    private void Sit(ulong seed, Money cash)
    {
        _world = TestPack.NewQuietWorld(seed, new RunRules { Surprises = false, StartingCash = Dollars(1_000_000_000_000) });
        if (cash > Cash) _world.Submit(_world.CentralBank, _world.Actors.LastNumber(_world.CentralBank) + 1, new TransferMoney(_world.MoneyIssuer, _world.PlayerCash, cash - Cash));
        Assert.Equal(Money.Max(cash, Dollars(1_000_000_000_000)), Cash);
        Ok(new VisitCasino("midnight_orchard"));
        Assert.True(_world.HasNoLimit(Guest));
    }

    private static readonly long[] Purses = { 1_000_000_000_000, 250_000_000_000_000, 5_000_000_000_000_000, 9_999_999_999_999_999 };

    [Fact]
    public void Without_a_limit_everything_in_the_bank_can_be_bet_at_once()
    {
        foreach (long purse in Purses)
        {
            Sit(5, Dollars(purse));
            (Money lowest, Money highest) = _world.BetsFor(Guest);
            if (purse <= 250_000_000_000_000) Assert.Equal(Cash, highest);
            else Assert.Contains("nobody could pay it out", No(new DealBlackjack(highest + Dollars(1))));
            No(new DealBlackjack(lowest - Dollars(1)));
            Ok(new DealBlackjack(highest));
            PlayOut();
            TestPack.Run(_world, 3);
            Assert.Equal(Money.Zero, _world.LedgerSum());
        }

        // The limits of the others stay as they were.
        Do(new LeaveCasino());
        Ok(new VisitCasino("brass_magpie"));
        Assert.False(_world.HasNoLimit(Guest));
        Assert.Contains("$5,000", No(new DealBlackjack(Dollars(6_000))));
    }

    [Theory]
    [InlineData(CasinoGame.Roulette)]
    [InlineData(CasinoGame.Slots)]
    [InlineData(CasinoGame.Blackjack)]
    [InlineData(CasinoGame.Holdem)]
    public void The_largest_win_without_a_limit_is_paid_and_taxed_to_the_cent(CasinoGame game)
    {
        int top = Pack.Symbols.Max(symbol => symbol.Pays);

        // The cards and wheels do not depend on the bet, so first look for the round that wins the most, and then bet everything on that one.
        CommandResult Round(Money stake)
        {
            CommandResult result = Do(game == CasinoGame.Roulette ? new SpinRoulette(new RouletteBet(RouletteSpot.Number, 17, stake)) : game == CasinoGame.Slots ? new PullSlots(stake) : game == CasinoGame.Blackjack ? new DealBlackjack(stake) : new DealHoldem(stake));
            while (Guest.IsPlaying && game == CasinoGame.Blackjack)
            {
                BlackjackMove best = Best(_world, Guest);
                if (!Do(new PlayBlackjack(best)).Accepted) Ok(new PlayBlackjack(BlackjackMove.Stand));
            }
            while (Guest.IsPlaying)
            {
                PokerTable table = Guest.Poker!;
                Ok(table.CanRaise(0) ? new PlayHoldem(PokerMove.Raise, Dollars(table.RaiseOf(0).Most)) : new PlayHoldem(PokerMove.Call));
            }
            return result;
        }
        bool Great() => Guest.Paid >= Guest.Staked * Fix.FromInt(game == CasinoGame.Roulette ? 36 : game == CasinoGame.Slots ? top : 2);
        int round = 0;
        Sit(5, Money.Zero);
        do
        {
            if (Cash < Dollars(500_000_000_000)) _world.Submit(_world.CentralBank, _world.Actors.LastNumber(_world.CentralBank) + 1, new TransferMoney(_world.MoneyIssuer, _world.PlayerCash, Dollars(1_000_000_000_000)));
            Assert.True(Round(_world.BetsFor(Guest).Lowest).Accepted);
            round++;
        }
        while (!Great() && round < 60_000);
        Assert.True(Great(), round + " rounds");
        foreach (long purse in Purses)
        {
            Sit(5, Dollars(purse));
            for (int i = 1; i < round && game != CasinoGame.Holdem; i++) Round(_world.BetsFor(Guest).Lowest);
            Money before = Cash, stake = game == CasinoGame.Slots ? _world.HighestPull(Guest) : game == CasinoGame.Holdem ? _world.BlindsFor(Guest).Last() : _world.BetsFor(Guest).Highest;
            Assert.True(Round(stake).Accepted);
            if (game != CasinoGame.Holdem) Assert.True(Great() || (game == CasinoGame.Blackjack && purse <= 250_000_000_000_000), game + " with " + purse);
            Assert.Equal(before - Guest.Staked + Guest.Paid, Cash);
            for (int i = 0; i < 40 && game == CasinoGame.Holdem && Cash > Dollars(100_000_000); i++) Assert.True(Round(_world.BlindsFor(Guest).Last()).Accepted);
            TestPack.Run(_world, 500); // past the day on which the tax on it is due
            Assert.Equal(Money.Zero, _world.LedgerSum());
        }
    }

    [Fact]
    public void A_guest_who_goes_home_has_the_cards_played_as_they_lie()
    {
        Ok(new VisitCasino("brass_magpie"));
        do Ok(new DealBlackjack(Dollars(500))); while (!Guest.IsPlaying);
        TestPack.Run(_world, GameWorld.IdleDays - 1);
        Assert.True(Guest.IsPlaying);
        TestPack.Run(_world, 2);
        Assert.False(Guest.IsThere || Guest.IsPlaying);
        Assert.Equal(Guest.Hands.Aggregate(Money.Zero, (sum, hand) => sum + hand.Paid), Guest.Paid);
        Assert.Contains(_world.TakeEvents(), e => e.Notice.Topic == NoticeTopic.Casino);
        Assert.Equal(Money.Zero, _world.LedgerSum());
    }

    [Fact]
    public void What_is_won_is_income_and_what_is_lost_only_counts_against_it()
    {
        Ok(new VisitCasino("marigold_court"));
        for (int i = 0; i < 50; i++) Ok(new SpinRoulette(new RouletteBet(RouletteSpot.Black, 0, Dollars(1_000))));
        Assert.Equal(Guest.Ever, Year.Winnings);
        var rules = _world.Taxes.Rules;
        TaxYear none = Year.Copy(), won = Year.Copy(), lost = Year.Copy();
        none.Winnings = Money.Zero;
        won.Winnings = Dollars(1_000_000);
        lost.Winnings = Dollars(-1_000_000);
        Assert.Equal(TaxMath.Work(rules, none).Total, TaxMath.Work(rules, lost).Total);
        Assert.True(TaxMath.Work(rules, won).Total > Dollars(300_000));
        int year = _world.Today.Year;
        while (_world.Today.Year == year) TestPack.Run(_world, 1);
        TestPack.Run(_world, 1);
        Assert.Equal(Money.Zero, Year.Winnings);
    }

    [Fact]
    public void A_save_keeps_the_cards_on_the_table_and_deals_the_same_next_ones()
    {
        var game = new LocalGameService(3, TestPack.Modern, new RunRules { Surprises = false, StartingCash = Dollars(4_000_000_000) });
        _world = game.World;
        Ok(new VisitCasino("midnight_orchard"));
        Ok(new SpinRoulette(new RouletteBet(RouletteSpot.Dozen, 2, Dollars(1_000_000))));
        Ok(new PullSlots(Dollars(1_000_000)));
        do Ok(new DealBlackjack(Dollars(1_000_000))); while (!Guest.IsPlaying);
        GameWorld again = LocalGameService.Open(SaveFile.FromBytes(game.Save("phone", 1).ToBytes()), TestPack.Modern).World;
        Assert.Equal(_world.StateHash(), again.StateHash());
        foreach (GameWorld world in new[] { _world, again })
        {
            _world = world;
            PlayOut();
            for (int i = 0; i < 20; i++) Ok(new PullSlots(Dollars(1_000_000)));
        }
        Assert.Equal(game.World.StateHash(), again.StateHash());
    }

    // ---- Owning one ----------------------------------------------------------------------------------------

    private Firm Build(string kind, long cash)
    {
        _world = TestPack.NewBusinessWorld(6, new RunRules { Surprises = false, StartingCash = Dollars(cash) });
        FirmKind all = _world.Firms.Settings.Find(kind)!;
        (Money site, Money papers, Money reserve) = _world.Firms.StartCosts(all);
        Ok(new FoundFirm(kind, _world.Goods.Settings.Regions[0].Id, "Own Luck", site + papers + reserve, 0));
        Firm firm = _world.Firms.OwnersFirms(_world.Player).Single();
        No(new VisitCasino("", firm.Number));
        Ok(new SetFirmBoss(firm.Number, 2, 0));
        TestPack.Run(_world, all.DaysToOpen + 2);
        Assert.Equal(1, firm.Sites);
        return firm;
    }

    [Fact]
    public void Playing_at_an_own_casino_moves_money_between_the_player_and_the_casino()
    {
        Firm firm = Build("casino", 1_000_000_000);
        Ok(new VisitCasino("", firm.Number));
        (Money lowest, Money highest) = _world.BetsFor(Guest);
        Assert.True(highest < _world.Firms.CashOf(firm));
        Money both = Cash + _world.Firms.CashOf(firm), sales = firm.Current.Sales, till = _world.Firms.CashOf(firm);
        for (int i = 0; i < 200; i++)
        {
            Ok(new DealBlackjack(lowest));
            PlayOut();
            Ok(new PullSlots(lowest));
            Ok(new SpinRoulette(new RouletteBet(RouletteSpot.Even, 0, lowest)));
            Assert.Equal(both, Cash + _world.Firms.CashOf(firm));
        }
        Assert.Equal(-Guest.Ever, _world.Firms.CashOf(firm) - till);
        Assert.Equal(-Guest.Ever, firm.Current.Sales - sales);
        TestPack.Run(_world, 200);
        for (int i = 1; i < firm.Reports.Count; i++) Assert.Equal(firm.Reports[i].Cash, firm.Reports[i - 1].Cash + firm.Reports[i].CashChange);
        Assert.Equal(Money.Zero, _world.LedgerSum());
    }

    /// <summary>Plays one hand to its end, mostly by going along.</summary>
    private void PlayPoker(Money blind, int round)
    {
        Money before = Cash, ever = Guest.Ever, winnings = Year.Winnings;
        Ok(new DealHoldem(blind));
        PokerTable table = Guest.Poker!;
        while (Guest.IsPlaying)
        {
            Assert.Equal(before - Dollars(table.Guest.In), Cash);
            if (table.ToCall(0) == 0) No(new PlayHoldem(PokerMove.Fold));
            else if (round % 3 == 0) Ok(new PlayHoldem(PokerMove.Fold));
            if (!Guest.IsPlaying) break;
            if (round % 4 == 1 && table.CanRaise(0))
            {
                (long least, long most) = table.RaiseOf(0);
                No(new PlayHoldem(PokerMove.Raise, Dollars(most + 1)));
                if (least > 1) No(new PlayHoldem(PokerMove.Raise, Dollars(least - 1)));
                Ok(new PlayHoldem(PokerMove.Raise, Dollars(least)));
            }
            else Ok(new PlayHoldem(PokerMove.Call));
        }
        Assert.Equal(Dollars(table.Guest.In), Guest.Staked);
        Assert.Equal(Dollars(table.Guest.Won), Guest.Paid);
        Assert.Equal(before + Guest.Paid - Guest.Staked, Cash);
        Assert.Equal(Guest.Paid - Guest.Staked, Guest.Ever - ever);
        Assert.Equal(Guest.Paid - Guest.Staked, Year.Winnings - winnings);
    }

    [Fact]
    public void Poker_moves_exactly_what_was_bet_and_won()
    {
        Ok(new VisitCasino("midnight_orchard"));
        No(new DealHoldem(Dollars(123)));
        No(new PlayHoldem(PokerMove.Call));
        List<Money> blinds = _world.BlindsFor(Guest);
        Assert.Equal(new[] { 1_000_000L, 10_000_000L }, blinds.Select(blind => blind.Cents / 100));
        No(new DealHoldem(Dollars(100_000_000))); // Twenty big blinds are more than there is in the bank.
        for (int round = 0; round < 120; round++) PlayPoker(blinds[0], round);
        Assert.Equal(Money.Zero, _world.LedgerSum());

        // Nobody can do something else while a hand waits.
        while (!Guest.IsPlaying) Ok(new DealHoldem(blinds[0]));
        foreach (Command other in new Command[] { new PullSlots(blinds[0]), new DealBlackjack(blinds[0]), new PlayBlackjack(BlackjackMove.Hit), new DealHoldem(blinds[0]), new LeaveCasino() }) No(other);
        while (Guest.IsPlaying) Ok(new PlayHoldem(PokerMove.Call));
        Ok(new PullSlots(blinds[0]));
        Assert.Null(Guest.Poker);
        Ok(new LeaveCasino());
    }

    [Fact]
    public void A_hand_of_poker_that_waits_is_saved_and_folded_when_the_guest_never_comes_back()
    {
        var game = new LocalGameService(3, TestPack.Modern, new RunRules { Surprises = false, StartingCash = Dollars(4_000_000) });
        _world = game.World;
        Ok(new VisitCasino("brass_magpie"));
        Money blind = _world.BlindsFor(Guest)[1];
        do Ok(new DealHoldem(blind));
        while (!Guest.IsPlaying || Guest.Poker!.ToCall(0) == 0);
        GameWorld copy = LocalGameService.Open(SaveFile.FromBytes(game.Save("phone", 1).ToBytes()), TestPack.Modern).World;
        Assert.Equal(_world.StateHash(), copy.StateHash());
        foreach (GameWorld world in new[] { _world, copy }) Assert.True(world.Submit(world.Player, world.Actors.LastNumber(world.Player) + 1, new PlayHoldem(PokerMove.Call)).Accepted);
        Assert.Equal(_world.StateHash(), copy.StateHash());
        while (!Guest.IsPlaying) Ok(new DealHoldem(blind));
        TestPack.Run(_world, GameWorld.IdleDays + 1);
        Assert.False(Guest.IsThere || Guest.IsPlaying);
        Assert.True(Guest.Poker!.IsOver);
        Assert.Equal(Money.Zero, _world.LedgerSum());
    }

    [Fact]
    public void At_an_own_poker_table_the_house_gets_its_part_of_the_pot_and_nothing_else()
    {
        Firm firm = Build("casino", 1_000_000_000);
        Ok(new VisitCasino("", firm.Number));
        Money blind = _world.BlindsFor(Guest)[0], till = _world.Firms.CashOf(firm), sales = firm.Current.Sales, taken = Money.Zero;
        for (int round = 0; round < 60; round++)
        {
            PlayPoker(blind, round);
            taken += Dollars(Guest.Poker!.Taken);
        }
        Assert.True(taken > Money.Zero);
        Assert.Equal(taken, _world.Firms.CashOf(firm) - till);
        Assert.Equal(taken, firm.Current.Sales - sales);
        Assert.Equal(Money.Zero, _world.LedgerSum());
    }

    [Theory]
    [InlineData("card_room", 20_000_000L)]
    [InlineData("casino", 1_000_000_000L)]
    [InlineData("casino_resort", 10_000_000_000L)]
    [InlineData("casino_city", 1_000_000_000_000L)]
    public void Casinos_earn_their_price_back_in_a_few_years(string kind, long cash)
    {
        Firm firm = Build(kind, cash);
        TestPack.Run(_world, 365 * 3);
        double profit = (double)firm.LastYear(q => q.OperatingProfit).Cents, cost = (double)_world.Firms.SiteCostNow(firm.Kind).Cents;
        Console.WriteLine($"{kind}: {profit / cost:P1} of its price a year, worth {(double)_world.Firms.ValueOf(firm).Cents / cost:F2} of it");
        Assert.InRange(profit / cost, 0.06, 0.45);
        Assert.InRange(firm.Busy(), 0.5, 1.0);
        Assert.Equal(Money.Zero, _world.LedgerSum());
    }

    [Fact]
    public void High_limits_bring_luck_and_bad_luck_but_no_better_price()
    {
        Firm firm = Build("casino", 1_000_000_000);
        No(new SetTableLimits(firm.Number, (TableLimits)9));
        Ok(new SetTableLimits(firm.Number, TableLimits.NoLimit));
        TestPack.Run(_world, 800);
        Assert.Contains(_world.TakeEvents(), e => e.Message.Contains("lucky night"));
        Assert.True(firm.Tables.Past.Count == 4 && firm.Tables.Past.Any(luck => luck != Money.Zero));
        Assert.True(FirmEngine.GainOf(TableLimits.NoLimit) > FirmEngine.GainOf(TableLimits.High) && FirmEngine.GainOf(TableLimits.High) > FirmEngine.GainOf(TableLimits.Usual) && FirmEngine.GainOf(TableLimits.Usual) > FirmEngine.GainOf(TableLimits.Low));
        Firm other = _world.Firms.Firms.First(item => item.Kind.IsCasino == false && item.Owner == null);
        Assert.False(Do(new SetTableLimits(other.Number, TableLimits.High)).Accepted);
    }

    [Fact]
    public void Every_casino_to_play_in_or_to_own_has_its_picture()
    {
        foreach (string id in Pack.Places.Select(place => place.Id).Concat(TestPack.Modern.Settings.Firms!.Kinds.Where(kind => kind.IsCasino).Select(kind => kind.Id)))
            Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "art", "photo", "casino-" + id + ".jpg")), id);
    }

    [Fact]
    public void A_pack_whose_slot_machines_pay_too_much_is_refused()
    {
        PackException error = Assert.Throws<PackException>(() => EraPack.Load(new TestPack().Replace("casino.json", "\"pays\": 800", "\"pays\": 999").Replace("casino.json", "\"pays\": 40", "\"pays\": 90")));
        Assert.Contains("pay back", error.Message);
    }
}

internal static class CasinoTestHelp
{
    public static double Busy(this Firm firm) => (double)firm.Reports[^1].Busy.Raw / Fix.Scale;
}
