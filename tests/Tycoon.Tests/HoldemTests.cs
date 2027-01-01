using System;
using System.Collections.Generic;
using System.Linq;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Life;
using Tycoon.Sim.World;
using Xunit;

namespace Tycoon.Tests;

/// <summary>Texas hold 'em: what hands are worth, who gets the pot, and that no simple trick beats the table.</summary>
public sealed class HoldemTests
{
    private readonly Xunit.Abstractions.ITestOutputHelper _output;
    public HoldemTests(Xunit.Abstractions.ITestOutputHelper output) => _output = output;

    private static List<PokerRegular> Regulars => TestPack.Modern.Settings.Casinos!.Regulars;

    /// <summary>Such as "As Td 2c".</summary>
    private static List<int> Cards(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(card => "A23456789TJQK".IndexOf(card[0]) + 13 * "shdc".IndexOf(card[1])).ToList();
    private static int Value(string own, string board) => Poker.ValueOf(Cards(own), Cards(board));

    [Fact]
    public void All_hands_of_five_cards_come_out_as_often_as_they_should()
    {
        var counts = new long[10];
        var hand = new int[5];
        var none = Array.Empty<int>();
        for (int a = 0; a < 52; a++) for (int b = a + 1; b < 52; b++) for (int c = b + 1; c < 52; c++) for (int d = c + 1; d < 52; d++) for (int e = d + 1; e < 52; e++)
        {
            (hand[0], hand[1], hand[2], hand[3], hand[4]) = (a, b, c, d, e);
            counts[(int)Poker.HandOf(Poker.ValueOf(hand, none))]++;
        }
        Assert.Equal(new long[] { 1_302_540, 1_098_240, 123_552, 54_912, 10_200, 5_108, 3_744, 624, 36, 4 }, counts);
    }

    [Theory]
    [InlineData("As Kd", "Ah 7c 2d 9s 4h", "Ad Qs", 1)] // The better card beside the pair.
    [InlineData("As 2d", "Ah Kc Qd 9s 8h", "Ad 3s", 0)] // Five cards count, so the small one does not.
    [InlineData("5s 2d", "Ah 3c 4d Ks Kh", "Kd 7s", 1)] // A straight from the ace to the five.
    [InlineData("6s 7d", "3h 4c 5d Ks Ah", "2d 9s", 1)] // Seven high beats five high.
    [InlineData("2s 2d", "2h Kc Kd 9s 8h", "Ks 7s", 1)] // A full house beats three kings.
    [InlineData("Qs Qd", "2h 2c 2d 2s Ah", "3s 4s", 0)] // The four on the table with the ace.
    [InlineData("As 3s", "Ks 9s 5s 9d 9h", "Kd Kh", -1)] // A flush against kings full.
    [InlineData("Ts 9s", "Js Qs Ks 2d 3d", "As 2s", 1)] // A straight flush against an ace high flush.
    [InlineData("Jh Jd", "Ts Tc 4d 4s 2h", "Ah Td", -1)] // Two pairs out of three against tens full.
    [InlineData("3h 3d", "8s 8c 9d 9s Kh", "7h 2d", 0)] // A third pair does not count, and the king plays for both.
    [InlineData("Ah Kd", "As Ad Kc Ks 2h", "Kh Qd", 1)] // Aces over kings against kings over aces.
    public void The_better_hand_wins(string own, string board, string other, int expected) => Assert.Equal(expected, Math.Sign(Value(own, board).CompareTo(Value(other, board))));

    /// <summary>Plays many hands at one table with the same way to decide.</summary>
    /// <returns>What it won for each 100 hands, in big blinds, and how far that can be off.</returns>
    private static (double Won, double Off, double Rake) Play(ulong seed, int hands, Func<PokerTable, Rng, (PokerMove, long)> decide)
    {
        const long blind = 100;
        Rng rng = Rng.ForStream(seed, "holdem test"), own = Rng.ForStream(seed, "guest");
        double sum = 0, squares = 0, rake = 0;
        var table = new PokerTable();
        for (int i = 0; i < hands; i++)
        {
            if (i % 200 == 0) (table = new PokerTable()).Open(blind, Regulars.Count, rng);
            table.Deal(100 * blind, Regulars, rng);
            long all = table.Seats.Sum(seat => seat.Stack + (table.IsOver ? 0 : seat.In)) + table.Taken;
            for (int turns = 0; !table.IsOver; turns++)
            {
                Assert.True(turns < 200 && table.Turn == 0 && table.Guest.Stack > 0 && !table.Guest.Folded);
                (PokerMove move, long to) = decide(table, own);
                if (move == PokerMove.Raise && !table.CanRaise(0)) move = PokerMove.Call;
                if (move == PokerMove.Fold && table.ToCall(0) == 0) move = PokerMove.Call;
                (long least, long most) = table.RaiseOf(0);
                table.Steps.Clear();
                table.Act(0, move, Math.Clamp(to, least, most));
                table.GoOn(Regulars, rng);
            }
            Assert.Equal(all, table.Seats.Sum(seat => seat.Stack) + table.Taken);
            Assert.Equal(table.Pot, table.Seats.Sum(seat => seat.Won) + table.Taken);
            Assert.True(table.IsSound(Regulars.Count) && table.Taken <= 3 * blind);
            double won = (table.Guest.Won - table.Guest.In) / (double)blind;
            sum += won;
            squares += won * won;
            rake += table.Taken / (double)blind;
        }
        return (sum / hands * 100, 2 * Math.Sqrt(squares / hands) / Math.Sqrt(hands) * 100, rake / hands * 100);
    }

    [Fact]
    public void No_simple_trick_beats_the_table()
    {
        int hands = int.Parse(Environment.GetEnvironmentVariable("HOLDEM_HANDS") ?? "4000");
        static long Pot(PokerTable t) => t.High + t.Pot;
        static int Start(PokerTable t) => Poker.StartOf(t.Guest.Cards[0], t.Guest.Cards[1]);
        static PokerHand Hand(PokerTable t) => Poker.HandOf(Poker.ValueOf(t.Guest.Cards, t.Board));
        static PokerHand There(PokerTable t) => Poker.HandOf(Poker.ValueOf(Array.Empty<int>(), t.Board));
        var tricks = new (string Name, Func<PokerTable, Rng, (PokerMove, long)> Way)[]
        {
            ("always calls", (t, _) => (PokerMove.Call, 0)),
            ("always folds", (t, _) => (PokerMove.Fold, 0)),
            ("always everything", (t, _) => (PokerMove.Raise, long.MaxValue)),
            ("always the smallest raise", (t, _) => (PokerMove.Raise, 0)),
            ("always the pot", (t, _) => (PokerMove.Raise, Pot(t))),
            ("everything with good cards", (t, _) => Start(t) >= 10 ? (PokerMove.Raise, long.MaxValue) : (PokerMove.Fold, 0)),
            ("steals the blinds", (t, _) => t.Board.Count == 0 && t.High <= t.Blind ? (PokerMove.Raise, t.Blind * 3) : Start(t) >= 12 ? (PokerMove.Call, 0) : (PokerMove.Fold, 0)),
            ("raises and bets once more", (t, _) => t.Board.Count == 0 && t.High <= t.Blind ? (PokerMove.Raise, t.Blind * 3) : t.Board.Count == 3 && t.High == 0 ? (PokerMove.Raise, Pot(t) * 2 / 3) : t.Board.Count > 0 && Hand(t) > There(t) ? (PokerMove.Call, 0) : (PokerMove.Fold, 0)),
            ("guesses", (t, rng) => ((PokerMove)(1 + rng.NextBelow(3)), t.High + 1 + rng.NextBelow(Pot(t) + 1))),
            ("good cards, bets what it has", (t, _) =>
            {
                if (t.Board.Count == 0) return Start(t) >= 9 ? (PokerMove.Raise, t.High * 3) : Start(t) >= 7 && t.High <= t.Blind * 4 ? (PokerMove.Call, 0) : (PokerMove.Fold, 0);
                PokerHand hand = Hand(t), there = There(t);
                bool strong = hand >= PokerHand.TwoPair && hand > there, top = hand == PokerHand.Pair && there == PokerHand.HighCard && t.Board.Max(Poker.RankOf) is int high && (t.Guest.Cards.Exists(c => Poker.RankOf(c) == high) || Poker.RankOf(t.Guest.Cards[0]) > high);
                if (strong || (top && t.High == 0)) return (PokerMove.Raise, t.High == 0 ? Pot(t) * 3 / 4 : t.High * 3);
                return top && t.ToCall(0) * 2 <= t.Pot ? (PokerMove.Call, 0) : (PokerMove.Fold, 0);
            }),
        };
        var results = new (double Won, double Off, double Rake)[tricks.Length];
        System.Threading.Tasks.Parallel.For(0, tricks.Length, i => results[i] = Play((ulong)(i + 1), hands, tricks[i].Way));
        for (int i = 0; i < tricks.Length; i++) _output.WriteLine($"{tricks[i].Name}: {results[i].Won:0.0} big blinds in 100 hands, give or take {results[i].Off:0.0}, the casino took {results[i].Rake:0.0}");
        for (int i = 0; i < tricks.Length; i++) Assert.True(results[i].Won - results[i].Off < (i == tricks.Length - 1 ? 15 : 0), tricks[i].Name + " wins " + results[i].Won);
    }
}
