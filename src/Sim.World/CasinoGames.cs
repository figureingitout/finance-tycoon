using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    /// <summary>Blackjack with six decks that are shuffled before every hand, so counting cards does not help. The dealer stands on every 17.</summary>
    public static class Blackjack
    {
        public const int Decks = 6;

        /// <summary>What the house keeps of each dollar bet by somebody who always does the best thing. Tests play it out.</summary>
        public static readonly Fix Edge = Fix.Ratio(5, 1_000);

        /// <summary>From 0 for an ace to 12 for a king.</summary>
        public static int RankOf(int card) => card % 13;

        /// <summary>0 spades, 1 hearts, 2 diamonds, 3 clubs.</summary>
        public static int SuitOf(int card) => card % 52 / 13;

        public static int PointsOf(int card) => Math.Min(10, RankOf(card) + 1);

        /// <summary>The best total, with one ace as 11 if that is not too much.</summary>
        public static int Total(List<int> cards, out bool soft)
        {
            int total = 0;
            bool ace = false;
            foreach (int card in cards)
            {
                total += PointsOf(card);
                ace |= RankOf(card) == 0;
            }
            soft = ace && total <= 11;
            return soft ? total + 10 : total;
        }

        public static int Total(List<int> cards) => Total(cards, out _);
        public static bool IsNatural(List<int> cards) => cards.Count == 2 && Total(cards) == 21;
    }

    public enum RouletteSpot
    {
        /// <summary>One number. 37 stands for the double zero.</summary>
        Number = 1,
        Red = 2,
        Black = 3,
        Odd = 4,
        Even = 5,
        Low = 6,
        High = 7,

        /// <summary>A dozen or a column, from 1 to 3.</summary>
        Dozen = 8,
        Column = 9,
    }

    /// <summary>A roulette wheel with a zero and a double zero.</summary>
    public static class Roulette
    {
        public const int Pockets = 38, DoubleZero = 37;
        public static readonly Fix Edge = Fix.Ratio(2, 38);

        /// <summary>The pockets in the order they have on the wheel.</summary>
        public static readonly int[] Wheel =
        {
            0, 28, 9, 26, 30, 11, 7, 20, 32, 17, 5, 22, 34, 15, 3, 24, 36, 13, 1, 37, 27, 10, 25, 29, 12, 8, 19, 31, 18, 6, 21, 33, 16, 4, 23, 35, 14, 2,
        };

        private static readonly int[] Reds = { 1, 3, 5, 7, 9, 12, 14, 16, 18, 19, 21, 23, 25, 27, 30, 32, 34, 36 };
        public static bool IsRed(int pocket) => Array.IndexOf(Reds, pocket) >= 0;

        public static bool Exists(RouletteSpot spot, int which)
        {
            switch (spot)
            {
                case RouletteSpot.Number: return which >= 0 && which <= DoubleZero;
                case RouletteSpot.Dozen:
                case RouletteSpot.Column: return which >= 1 && which <= 3;
                default: return spot >= RouletteSpot.Red && spot <= RouletteSpot.High && which == 0;
            }
        }

        public static bool Covers(RouletteSpot spot, int which, int pocket)
        {
            if (spot == RouletteSpot.Number) return pocket == which;
            if (pocket == 0 || pocket == DoubleZero) return false;
            switch (spot)
            {
                case RouletteSpot.Red: return IsRed(pocket);
                case RouletteSpot.Black: return !IsRed(pocket);
                case RouletteSpot.Odd: return pocket % 2 == 1;
                case RouletteSpot.Even: return pocket % 2 == 0;
                case RouletteSpot.Low: return pocket <= 18;
                case RouletteSpot.High: return pocket > 18;
                case RouletteSpot.Dozen: return (pocket - 1) / 12 + 1 == which;
                default: return (pocket - 1) % 3 + 1 == which;
            }
        }

        /// <summary>What a won dollar brings on top of itself.</summary>
        public static int Pays(RouletteSpot spot) => spot == RouletteSpot.Number ? 35 : spot == RouletteSpot.Dozen || spot == RouletteSpot.Column ? 2 : 1;
    }

    public sealed class RouletteBet
    {
        public RouletteBet() { }

        public RouletteBet(RouletteSpot spot, int which, Money stake)
        {
            Spot = spot;
            Which = which;
            Stake = stake;
        }

        public RouletteSpot Spot { get; private set; }
        public int Which { get; private set; }
        public Money Stake { get; private set; }

        internal static RouletteBet Sync(StateSync s, RouletteBet bet)
        {
            bet ??= new RouletteBet();
            bet.Spot = (RouletteSpot)s.Value("spot", (int)bet.Spot);
            bet.Which = s.Value("which", bet.Which);
            bet.Stake = s.Value("stake", bet.Stake);
            return bet;
        }
    }

    /// <summary>One hand of the player at a blackjack table.</summary>
    public sealed class BlackjackHand
    {
        public List<int> Cards { get; } = new List<int>();
        public Money Stake { get; internal set; }

        /// <summary>No more cards for this one.</summary>
        public bool IsDone { get; internal set; }

        /// <summary>What it brought back, once the round is over.</summary>
        public Money Paid { get; internal set; }

        internal static BlackjackHand Sync(StateSync s, BlackjackHand hand)
        {
            hand ??= new BlackjackHand();
            s.List("cards", hand.Cards, (x, card) => x.Value("card", card));
            hand.Stake = s.Value("stake", hand.Stake);
            hand.IsDone = s.Value("is_done", hand.IsDone);
            hand.Paid = s.Value("paid", hand.Paid);
            return hand;
        }
    }

    public enum CasinoGame
    {
        None = 0,
        Blackjack = 1,
        Roulette = 2,
        Slots = 3,
        Holdem = 4,
    }

    /// <summary>What a person does in casinos: the visit that is going on, the last round, and all visits together.</summary>
    public sealed class CasinoGuest
    {
        public ActorId Actor { get; internal set; }

        /// <summary>The casino they are in, or empty. One of their own is a business, by its number.</summary>
        public string Place { get; internal set; } = "";
        public int Firm { get; internal set; }
        public bool IsThere => Place.Length > 0 || Firm > 0;

        /// <summary>The day of the last bet, or of coming in.</summary>
        public GameDate LastPlayed { get; internal set; }

        /// <summary>Hands, spins and pulls in this visit.</summary>
        public int Rounds { get; internal set; }

        /// <summary>Won less lost, for this visit and for all of them, and everything that was ever bet.</summary>
        public Money Tonight { get; internal set; }
        public Money Ever { get; internal set; }
        public Money Bet { get; internal set; }
        public int Visits { get; internal set; }
        public Money BestRound { get; internal set; }

        /// <summary>The last round, which is still going on while a hand waits for its player.</summary>
        public CasinoGame Game { get; internal set; }
        public bool IsPlaying { get; internal set; }
        public Money Staked { get; internal set; }
        public Money Paid { get; internal set; }

        /// <summary>The cards on the table. Each is a place in the six decks. The dealer's second one is face down while a hand is going on.</summary>
        public List<BlackjackHand> Hands { get; } = new List<BlackjackHand>();
        public List<int> Dealer { get; } = new List<int>();
        public int Turn { get; internal set; }

        /// <summary>Where the ball lies, and what was on the table.</summary>
        public int Pocket { get; internal set; }
        public List<RouletteBet> Bets { get; } = new List<RouletteBet>();

        /// <summary>What the three reels show.</summary>
        public List<int> Reels { get; } = new List<int>();

        /// <summary>The poker table they sit at, or null.</summary>
        public PokerTable? Poker { get; internal set; }

        internal static CasinoGuest Sync(StateSync s, CasinoGuest guest)
        {
            guest ??= new CasinoGuest();
            guest.Actor = new ActorId(s.Value("actor", guest.Actor.Value));
            guest.Place = s.Value("place", guest.Place);
            guest.Firm = s.Value("firm", guest.Firm);
            guest.LastPlayed = s.Value("last_played", guest.LastPlayed);
            guest.Rounds = s.Value("rounds", guest.Rounds);
            guest.Tonight = s.Value("tonight", guest.Tonight);
            guest.Ever = s.Value("ever", guest.Ever);
            guest.Bet = s.Value("bet", guest.Bet);
            guest.Visits = s.Value("visits", guest.Visits);
            guest.BestRound = s.Value("best_round", guest.BestRound);
            guest.Game = (CasinoGame)s.Value("game", (int)guest.Game);
            guest.IsPlaying = s.Value("is_playing", guest.IsPlaying);
            guest.Staked = s.Value("staked", guest.Staked);
            guest.Paid = s.Value("paid", guest.Paid);
            s.List("hands", guest.Hands, BlackjackHand.Sync);
            s.List("dealer", guest.Dealer, (x, card) => x.Value("card", card));
            guest.Turn = s.Value("turn", guest.Turn);
            guest.Pocket = s.Value("pocket", guest.Pocket);
            s.List("bets", guest.Bets, RouletteBet.Sync);
            s.List("reels", guest.Reels, (x, symbol) => x.Value("symbol", symbol));
            if (s.Value("at_poker", guest.Poker != null)) s.Group("poker", x => guest.Poker = PokerTable.Sync(x, guest.Poker ?? new PokerTable()));
            else guest.Poker = null;
            return guest;
        }
    }
}
