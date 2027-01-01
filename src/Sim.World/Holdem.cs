using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    /// <summary>What five cards are worth, from the lowest to the highest.</summary>
    public enum PokerHand
    {
        HighCard = 0,
        Pair = 1,
        TwoPair = 2,
        ThreeOfAKind = 3,
        Straight = 4,
        Flush = 5,
        FullHouse = 6,
        FourOfAKind = 7,
        StraightFlush = 8,
        RoyalFlush = 9,
    }

    /// <summary>Compares hands of poker. Cards are numbered as at blackjack, from 0 to 51.</summary>
    public static class Poker
    {
        public const int Cards = 52, Seats = 6, Streets = 4;

        /// <summary>From 2 to 14 for an ace.</summary>
        public static int RankOf(int card) => card % 13 == 0 ? 14 : card % 13 + 1;

        public static PokerHand HandOf(int value) => (PokerHand)(value >> 20);

        /// <summary>The best five of five to seven cards. The higher number wins, and the same number shares the pot.</summary>
        public static int ValueOf(IReadOnlyList<int> own, IReadOnlyList<int> board)
        {
            // Four bits for each rank count the cards, and one mask for each suit holds its ranks.
            ulong counts = 0;
            int spades = 0, hearts = 0, diamonds = 0, clubs = 0;
            for (int i = 0; i < own.Count + board.Count; i++)
            {
                int card = i < own.Count ? own[i] : board[i - own.Count], rank = RankOf(card), bit = 1 << rank;
                counts += 1UL << (rank * 4);
                switch (card / 13)
                {
                    case 0: spades |= bit; break;
                    case 1: hearts |= bit; break;
                    case 2: diamonds |= bit; break;
                    default: clubs |= bit; break;
                }
            }
            int suited = Bits(spades) >= 5 ? spades : Bits(hearts) >= 5 ? hearts : Bits(diamonds) >= 5 ? diamonds : Bits(clubs) >= 5 ? clubs : 0;
            if (suited != 0)
            {
                int high = StraightIn(suited);
                if (high > 0) return Make(high == 14 ? PokerHand.RoyalFlush : PokerHand.StraightFlush, high);
            }
            int four = 0, three = 0, secondThree = 0, pair = 0, secondPair = 0, all = spades | hearts | diamonds | clubs;
            for (int rank = 14; rank >= 2; rank--)
            {
                int count = (int)((counts >> (rank * 4)) & 15);
                if (count == 4) four = rank;
                else if (count == 3)
                {
                    if (three == 0) three = rank;
                    else secondThree = rank;
                }
                else if (count == 2)
                {
                    if (pair == 0) pair = rank;
                    else if (secondPair == 0) secondPair = rank;
                }
            }
            if (four > 0) return Make(PokerHand.FourOfAKind, four, Highest(all & ~(1 << four), 1));
            if (three > 0 && (secondThree > 0 || pair > 0)) return Make(PokerHand.FullHouse, three, Math.Max(secondThree, pair));
            if (suited != 0) return ((int)PokerHand.Flush << 20) | Highest(suited, 5);
            int straight = StraightIn(all);
            if (straight > 0) return Make(PokerHand.Straight, straight);
            if (three > 0) return Make(PokerHand.ThreeOfAKind, three, Highest(all & ~(1 << three), 2));
            if (secondPair > 0) return Make(PokerHand.TwoPair, pair << 4 | secondPair, Highest(all & ~(1 << pair) & ~(1 << secondPair), 1));
            if (pair > 0) return Make(PokerHand.Pair, pair, Highest(all & ~(1 << pair), 3));
            return Highest(all, 5);
        }

        private static int Make(PokerHand hand, int first, int rest = 0) => ((int)hand << 20) | (first << 12) | rest;

        /// <summary>The highest ranks of a mask, four bits for each.</summary>
        private static int Highest(int mask, int count)
        {
            int value = 0;
            for (int rank = 14; rank >= 2 && count > 0; rank--)
            {
                if ((mask & (1 << rank)) == 0) continue;
                value = (value << 4) | rank;
                count--;
            }
            return value;
        }

        /// <summary>The highest card of a straight, or 0. An ace can also stand below a 2.</summary>
        private static int StraightIn(int mask)
        {
            if ((mask & (1 << 14)) != 0) mask |= 1 << 1;
            for (int high = 14; high >= 5; high--) if (((mask >> (high - 4)) & 31) == 31) return high;
            return 0;
        }

        private static int Bits(int mask)
        {
            int count = 0;
            for (; mask != 0; mask &= mask - 1) count++;
            return count;
        }

        /// <summary>How good two cards are before any others lie on the table, from 0 to 20. An old rule of thumb of good players.</summary>
        public static int StartOf(int first, int second)
        {
            int high = Math.Max(RankOf(first), RankOf(second)), low = Math.Min(RankOf(first), RankOf(second));
            int points = high == 14 ? 20 : high == 13 ? 16 : high == 12 ? 14 : high == 11 ? 12 : high; // In halves.
            if (high == low) return Math.Max(10, points * 2) / 2;
            if (first / 13 == second / 13) points += 4;
            int gap = high - low - 1;
            points -= gap == 0 ? 0 : gap == 1 ? 2 : gap == 2 ? 4 : gap == 3 ? 8 : 10;
            if (gap <= 1 && high < 12) points += 2;
            return Math.Max(0, (points + 1) / 2);
        }
    }

    /// <summary>Somebody who often sits at the poker tables, and how they play.</summary>
    public sealed class PokerRegular
    {
        public string Id = "";
        public string Name = "";
        public string About = "";

        /// <summary>How much more than an even chance they want before they put money in, in thousandths.</summary>
        public int Careful;

        /// <summary>How often they raise with a good hand, and with nothing, in thousandths.</summary>
        public int Bold, Bluffs;
    }

    public enum PokerMove
    {
        Fold = 1,

        /// <summary>Checks if nobody bet more, and calls otherwise.</summary>
        Call = 2,

        /// <summary>Bets or raises to an amount.</summary>
        Raise = 3,
    }

    public enum PokerStepKind
    {
        /// <summary>A forced bet before the cards.</summary>
        Blind = 1,
        Deal = 2,
        Fold = 3,
        Check = 4,
        Call = 5,
        Bet = 6,
        Raise = 7,

        /// <summary>The next cards on the table.</summary>
        Street = 8,

        /// <summary>Everybody who is still in shows their cards.</summary>
        Show = 9,
        Win = 10,
    }

    /// <summary>One thing that happened at the table, in the order it happened.</summary>
    public sealed class PokerStep
    {
        public PokerStepKind Kind { get; internal set; }

        /// <summary>Who did it, or how many cards lie on the table now.</summary>
        public int Who { get; internal set; }

        /// <summary>What they put in with it or won, in dollars.</summary>
        public long Dollars { get; internal set; }
        public bool AllIn { get; internal set; }

        internal static PokerStep Sync(StateSync s, PokerStep step)
        {
            step ??= new PokerStep();
            step.Kind = (PokerStepKind)s.Value("kind", (int)step.Kind);
            step.Who = s.Value("who", step.Who);
            step.Dollars = s.Value("dollars", step.Dollars);
            step.AllIn = s.Value("all_in", step.AllIn);
            return step;
        }
    }

    public sealed class PokerSeat
    {
        /// <summary>The place of a regular in the list of the settings, or below zero for the guest who plays the game.</summary>
        public int Regular { get; internal set; } = -1;

        /// <summary>In whole dollars: what is in front of them, what they bet since the last cards, and in the whole hand.</summary>
        public long Stack { get; internal set; }
        public long Bet { get; internal set; }
        public long In { get; internal set; }

        /// <summary>What they got out of the pot, or back.</summary>
        public long Won { get; internal set; }
        public bool Folded { get; internal set; }

        /// <summary>Still has to say something before the next cards come, and may raise with it.</summary>
        internal bool MustAct, MayRaise;

        /// <summary>How often they raised before the first three cards, and whether they bet since the last ones.</summary>
        internal int Raises;
        internal bool Pushed;
        public List<int> Cards { get; } = new List<int>();
        public bool IsAllIn => !Folded && Stack == 0 && In > 0;

        internal static PokerSeat Sync(StateSync s, PokerSeat seat)
        {
            seat ??= new PokerSeat();
            seat.Regular = s.Value("regular", seat.Regular);
            seat.Stack = s.Value("stack", seat.Stack);
            seat.Bet = s.Value("bet", seat.Bet);
            seat.In = s.Value("in", seat.In);
            seat.Won = s.Value("won", seat.Won);
            seat.Folded = s.Value("folded", seat.Folded);
            seat.MustAct = s.Value("must_act", seat.MustAct);
            seat.MayRaise = s.Value("may_raise", seat.MayRaise);
            seat.Raises = s.Value("raises", seat.Raises);
            seat.Pushed = s.Value("pushed", seat.Pushed);
            s.List("cards", seat.Cards, (x, card) => x.Value("card", card));
            return seat;
        }
    }

    /// <summary>
    /// A table of no-limit Texas hold 'em with six seats. The guest has the first one. The others know only their own cards
    /// and what everybody can see.
    /// </summary>
    public sealed class PokerTable
    {
        /// <summary>A full stack, in big blinds.</summary>
        public const int FullStack = 100;

        /// <summary>The casino takes this part of a pot, and never more than some big blinds. Nothing if the hand ends before the first three cards.</summary>
        public static readonly Fix Rake = Fix.Ratio(5, 100);
        public const int MostRake = 3;
        private const int Tries = 90;

        /// <summary>The big blind in dollars.</summary>
        public long Blind { get; internal set; }
        public int Button { get; internal set; }

        /// <summary>Whose turn it is. The table only ever waits for the guest.</summary>
        public int Turn { get; internal set; }
        public bool IsOver { get; internal set; } = true;

        /// <summary>The last hand ended with open cards.</summary>
        public bool IsShown { get; internal set; }

        /// <summary>The highest bet since the last cards, and how much the next raise must add.</summary>
        public long High { get; internal set; }
        public long Step { get; internal set; }

        /// <summary>What the casino took from the last pot.</summary>
        public long Taken { get; internal set; }
        public List<PokerSeat> Seats { get; } = new List<PokerSeat>();
        public List<int> Board { get; } = new List<int>();

        /// <summary>Everything since the guest last did something.</summary>
        public List<PokerStep> Steps { get; } = new List<PokerStep>();
        public PokerSeat Guest => Seats[0];

        public long Pot
        {
            get
            {
                long pot = 0;
                foreach (PokerSeat seat in Seats) pot += seat.In;
                return pot;
            }
        }

        // ---- What the guest can do -------------------------------------------------------------------------

        public long ToCall(int seat) => Math.Min(High - Seats[seat].Bet, Seats[seat].Stack);

        /// <summary>The smallest and the largest total bet somebody can raise to. All of a stack is always allowed.</summary>
        public (long Least, long Most) RaiseOf(int seat)
        {
            long most = Seats[seat].Bet + Seats[seat].Stack;
            return (Math.Min(most, High + Step), most);
        }

        public bool CanRaise(int seat)
        {
            if (!Seats[seat].MayRaise || Seats[seat].Bet + Seats[seat].Stack <= High) return false;

            // Against people who have nothing left to put in there is no reason to raise.
            for (int i = 0; i < Seats.Count; i++) if (i != seat && !Seats[i].Folded && Seats[i].Stack > 0) return true;
            return false;
        }

        // ---- A new hand ------------------------------------------------------------------------------------

        internal void Open(long blind, int regulars, Rng rng)
        {
            Blind = blind;
            Seats.Clear();
            Seats.Add(new PokerSeat());
            while (Seats.Count < Poker.Seats) Seats.Add(NewFace(regulars, rng));
            Button = (int)rng.NextBelow(Poker.Seats);
        }

        private PokerSeat NewFace(int regulars, Rng rng)
        {
            while (true)
            {
                int who = (int)rng.NextBelow(regulars);
                if (!Seats.Exists(seat => seat.Regular == who)) return new PokerSeat { Regular = who, Stack = FullStack * Blind };
            }
        }

        /// <param name="stack">What the guest has in front of them, in dollars.</param>
        internal void Deal(long stack, List<PokerRegular> regulars, Rng rng)
        {
            for (int i = 1; i < Seats.Count; i++)
            {
                // Somebody without money goes home, and somebody else sits down.
                if (Seats[i].Stack == 0) Seats[i] = NewFace(regulars.Count, rng);
                else Seats[i].Stack = Math.Max(Seats[i].Stack, FullStack * Blind);
            }
            Seats[0].Stack = stack;
            Board.Clear();
            Steps.Clear();
            IsOver = IsShown = false;
            Taken = 0;
            foreach (PokerSeat seat in Seats)
            {
                seat.Bet = seat.In = seat.Won = 0;
                seat.Folded = seat.Pushed = false;
                seat.Raises = 0;
                seat.Cards.Clear();
            }
            Button = (Button + 1) % Seats.Count;
            for (int round = 0; round < 2; round++) for (int i = 1; i <= Seats.Count; i++) Seats[(Button + i) % Seats.Count].Cards.Add(Draw(rng));
            int small = (Button + 1) % Seats.Count, big = (Button + 2) % Seats.Count;
            Put(small, Math.Min(Seats[small].Stack, Math.Max(1, Blind / 2)), PokerStepKind.Blind);
            Put(big, Math.Min(Seats[big].Stack, Blind), PokerStepKind.Blind);
            Note(PokerStepKind.Deal, 0, 0);
            High = Step = Blind;
            AskEverybody();
            Turn = big;
            GoOn(regulars, rng);
        }

        private int Draw(Rng rng)
        {
            while (true)
            {
                int card = (int)rng.NextBelow(Poker.Cards);
                if (!Board.Contains(card) && !Seats.Exists(seat => seat.Cards.Contains(card))) return card;
            }
        }

        private void AskEverybody()
        {
            foreach (PokerSeat seat in Seats) seat.MustAct = seat.MayRaise = !seat.Folded && seat.Stack > 0;
        }

        private void Note(PokerStepKind kind, int who, long dollars, bool allIn = false) => Steps.Add(new PokerStep { Kind = kind, Who = who, Dollars = dollars, AllIn = allIn });

        private void Put(int who, long dollars, PokerStepKind kind)
        {
            PokerSeat seat = Seats[who];
            seat.Stack -= dollars;
            seat.Bet += dollars;
            seat.In += dollars;
            Note(kind, who, dollars, seat.Stack == 0);
        }

        // ---- Betting ---------------------------------------------------------------------------------------

        /// <summary>What somebody on turn does. The caller has checked that it is allowed.</summary>
        /// <param name="to">For a raise: the total bet since the last cards.</param>
        internal void Act(int who, PokerMove move, long to)
        {
            PokerSeat seat = Seats[who];
            seat.MustAct = seat.MayRaise = false;
            if (move == PokerMove.Fold)
            {
                seat.Folded = true;
                Note(PokerStepKind.Fold, who, 0);
                return;
            }
            if (move == PokerMove.Call)
            {
                long call = ToCall(who);
                if (call == 0) Note(PokerStepKind.Check, who, 0);
                else Put(who, call, PokerStepKind.Call);
                return;
            }
            long by = to - High;
            bool isFirst = High == 0;
            High = to;
            seat.Pushed = true;
            if (Board.Count == 0) seat.Raises++;
            Put(who, to - seat.Bet, isFirst ? PokerStepKind.Bet : PokerStepKind.Raise);

            // Less than a full raise, by somebody who has no more, lets the others call it but not raise again.
            bool isFull = by >= Step;
            if (isFull) Step = by;
            for (int i = 0; i < Seats.Count; i++)
            {
                PokerSeat other = Seats[i];
                if (i == who || other.Folded || other.Stack == 0) continue;
                other.MustAct = true;
                if (isFull) other.MayRaise = true;
            }
        }

        /// <summary>Plays until the guest has to decide something or the hand is over.</summary>
        internal void GoOn(List<PokerRegular> regulars, Rng rng)
        {
            while (true)
            {
                int left = 0, able = 0;
                foreach (PokerSeat seat in Seats)
                {
                    if (seat.Folded) continue;
                    left++;
                    if (seat.Stack > 0) able++;
                }
                if (left == 1)
                {
                    Finish(false);
                    return;
                }
                int next = -1;
                for (int i = 1; i <= Seats.Count && next < 0; i++)
                {
                    int at = (Turn + i) % Seats.Count;
                    if (!Seats[at].MustAct) continue;

                    // Nobody is left to bet against, and the bet is matched already.
                    if (able == 1 && ToCall(at) == 0) Seats[at].MustAct = false;
                    else next = at;
                }
                if (next >= 0)
                {
                    Turn = next;
                    if (next == 0) return;
                    Decide(next, regulars[Seats[next].Regular], rng);
                    continue;
                }
                if (Board.Count == 5)
                {
                    Finish(true);
                    return;
                }
                do Board.Add(Draw(rng)); while (Board.Count < 3);
                Note(PokerStepKind.Street, Board.Count, 0);
                High = 0;
                Step = Blind;
                foreach (PokerSeat seat in Seats)
                {
                    seat.Bet = 0;
                    seat.Pushed = false;
                }
                AskEverybody();
                Turn = Button;
            }
        }

        // ---- The end ---------------------------------------------------------------------------------------

        private void Finish(bool showdown)
        {
            IsOver = true;
            IsShown = showdown;
            if (showdown) Note(PokerStepKind.Show, 0, 0);
            var values = new int[Seats.Count];
            for (int i = 0; i < Seats.Count; i++) if (!Seats[i].Folded) values[i] = showdown ? Poker.ValueOf(Seats[i].Cards, Board) : 1;

            // Whoever is all in can win from each of the others only as much as they put in themselves. So the pot has layers.
            var layers = new List<(long Dollars, List<int> Winners, bool IsReturn)>();
            long below = 0, contested = 0;
            while (true)
            {
                long next = long.MaxValue;
                foreach (PokerSeat seat in Seats) if (seat.In > below) next = Math.Min(next, seat.In);
                if (next == long.MaxValue) break;
                long dollars = 0;
                int best = 0, paid = 0;
                var winners = new List<int>();
                for (int i = 0; i < Seats.Count; i++)
                {
                    if (Seats[i].In < next) continue;
                    dollars += next - below;
                    paid++;
                    if (Seats[i].Folded || values[i] < best) continue;
                    if (values[i] > best) winners.Clear();
                    best = values[i];
                    winners.Add(i);
                }

                // What nobody else matched goes back. What only people who folded matched belongs to whoever won the layer below.
                bool isReturn = paid == 1;
                if (winners.Count == 0) winners = layers[layers.Count - 1].Winners;
                if (!isReturn) contested += dollars;
                layers.Add((dollars, winners, isReturn));
                below = next;
            }
            long rake = Board.Count < 3 ? 0 : Math.Min((Money.FromUnits(contested) * Rake).Cents / 100, MostRake * Blind);
            Taken = rake;
            foreach ((long dollars, List<int> winners, bool isReturn) in layers)
            {
                long taken = isReturn ? 0 : Math.Min(rake, dollars), share = (dollars - taken) / winners.Count, rest = dollars - taken - share * winners.Count;
                rake -= taken;

                // A dollar that cannot be shared goes to whoever sits closest to the left of the button.
                for (int i = 1; i <= Seats.Count; i++)
                {
                    int at = (Button + i) % Seats.Count;
                    if (!winners.Contains(at)) continue;
                    Seats[at].Won += share + (rest > 0 ? 1 : 0);
                    if (rest > 0) rest--;
                }
            }
            for (int i = 0; i < Seats.Count; i++)
            {
                Seats[i].Stack += Seats[i].Won;
                Seats[i].MustAct = Seats[i].MayRaise = false;
                if (Seats[i].Won > 0) Note(PokerStepKind.Win, i, Seats[i].Won);
            }
        }

        // ---- How the others think --------------------------------------------------------------------------

        private void Decide(int who, PokerRegular self, Rng rng)
        {
            PokerSeat seat = Seats[who];
            int rivals = 0;
            for (int i = 0; i < Seats.Count; i++) if (i != who && !Seats[i].Folded) rivals++;
            long call = ToCall(who), pot = Pot, blind = Blind;
            int chance = ChanceOf(who, rng), even = 1_000 / (rivals + 1);
            bool mayRaise = CanRaise(who), isStart = Board.Count == 0;
            bool inTheMood = rng.NextBelow(1_000) < self.Bold, bluffs = rng.NextBelow(1_000) < self.Bluffs;
            if (call == 0)
            {
                bool isGood = chance > even * 3 / 2 || chance > 620, isTry = bluffs && rivals <= 2;
                if (mayRaise && ((isGood && inTheMood) || isTry)) Raise(who, pot * (isGood ? 50 + rng.NextBelow(40) : 45 + rng.NextBelow(25)) / 100, rng);
                else Act(who, PokerMove.Call, 0);
                return;
            }

            // A call must win often enough to pay for itself. Large bets are made with better hands than small ones, and careful people want more.
            long need = call * 1_000 / (pot + call) + self.Careful;
            if (isStart)
            {
                int start = Poker.StartOf(seat.Cards[0], seat.Cards[1]), least = 6 + self.Careful / 25;
                if (High > blind) least += 2;
                if (High > blind * 5) least += 3;
                if (High > blind * 15) least += 2;
                bool isCheap = call <= blind / 2 + 1 && start >= 4;
                if (mayRaise && start >= least + 2 && inTheMood && (High <= blind * 5 || start >= 14)) Raise(who, High == blind ? blind * 2 + pot / 3 : High * 2, rng);
                else if (mayRaise && bluffs && High == blind && start >= 5) Raise(who, blind * 2, rng);
                else Act(who, start >= least || isCheap || (start >= least - 2 && chance > need + 60 && High <= blind * 5) ? PokerMove.Call : PokerMove.Fold, 0);
                return;
            }
            if (mayRaise && (chance > 780 || (chance > 690 && call * 3 < pot)) && inTheMood) Raise(who, High * 2 + (pot - call) / 3, rng);
            else if (mayRaise && bluffs && rivals == 1 && call * 2 < pot && rng.NextBelow(4) == 0) Raise(who, High * 2 + pot / 4, rng);
            else Act(who, chance >= need ? PokerMove.Call : PokerMove.Fold, 0);
        }

        /// <param name="more">What comes on top of the highest bet.</param>
        private void Raise(int who, long more, Rng rng)
        {
            (long least, long most) = RaiseOf(who);

            // People bet round amounts.
            long unit = Math.Max(1, Blind / 2), to = (High + more + unit / 2) / unit * unit;
            to = Math.Max(least, Math.Min(most, to));

            // Somebody who has put in most of their money anyway puts in the rest.
            if (to * 10 > most * 7) to = most;
            Act(who, PokerMove.Raise, to);
        }

        /// <summary>How often this hand wins against what the others may hold, in thousandths. It is tried out with cards that could still come.</summary>
        private int ChanceOf(int who, Rng rng)
        {
            var used = new bool[Poker.Cards];
            foreach (int card in Seats[who].Cards) used[card] = true;
            foreach (int card in Board) used[card] = true;
            var board = new List<int>(5);
            var hand = new int[2];
            var drawn = new List<int>(2 * Poker.Seats);
            long won = 0;
            for (int attempt = 0; attempt < Tries; attempt++)
            {
                int Any()
                {
                    while (true)
                    {
                        int card = (int)rng.NextBelow(Poker.Cards);
                        if (used[card]) continue;
                        return card;
                    }
                }
                drawn.Clear();
                var hands = new List<int[]>();
                for (int i = 0; i < Seats.Count; i++)
                {
                    if (i == who || Seats[i].Folded) continue;

                    // Somebody who raised seldom holds nothing.
                    PokerSeat other = Seats[i];
                    int least = other.Raises >= 2 ? 10 : other.Raises == 1 ? 7 : other.In >= Blind * 2 ? 5 : 0;
                    for (int search = 0; ; search++)
                    {
                        hand[0] = Any();
                        do hand[1] = Any(); while (hand[1] == hand[0]);
                        if (search >= 12) break;
                        if (Poker.StartOf(hand[0], hand[1]) < least && rng.NextBelow(10) > 0) continue;
                        if (other.Pushed && Board.Count >= 3 && !HasSomething(hand) && rng.NextBelow(10) > 2) continue;
                        break;
                    }
                    used[hand[0]] = used[hand[1]] = true;
                    drawn.Add(hand[0]);
                    drawn.Add(hand[1]);
                    hands.Add(new[] { hand[0], hand[1] });
                }
                board.Clear();
                board.AddRange(Board);
                while (board.Count < 5)
                {
                    int card = Any();
                    used[card] = true;
                    drawn.Add(card);
                    board.Add(card);
                }
                int own = Poker.ValueOf(Seats[who].Cards, board), same = 1;
                bool isBest = true;
                foreach (int[] other in hands)
                {
                    int value = Poker.ValueOf(other, board);
                    if (value > own) isBest = false;
                    else if (value == own) same++;
                }
                if (isBest) won += 1_000 / same;
                foreach (int card in drawn) used[card] = false;
            }
            return (int)(won / Tries);
        }

        /// <summary>Whether two cards make more out of the table than lies there for everybody.</summary>
        private bool HasSomething(int[] hand)
        {
            bool first = false, second = false;
            foreach (int card in Board)
            {
                first |= Poker.RankOf(card) == Poker.RankOf(hand[0]);
                second |= Poker.RankOf(card) == Poker.RankOf(hand[1]);
            }
            return first || second || Poker.RankOf(hand[0]) == Poker.RankOf(hand[1]) || Poker.HandOf(Poker.ValueOf(hand, Board)) >= PokerHand.Straight;
        }

        internal static PokerTable Sync(StateSync s, PokerTable table)
        {
            table.Blind = s.Value("blind", table.Blind);
            table.Button = s.Value("button", table.Button);
            table.Turn = s.Value("turn", table.Turn);
            table.IsOver = s.Value("is_over", table.IsOver);
            table.IsShown = s.Value("is_shown", table.IsShown);
            table.High = s.Value("high", table.High);
            table.Step = s.Value("step", table.Step);
            table.Taken = s.Value("taken", table.Taken);
            s.List("seats", table.Seats, PokerSeat.Sync);
            s.List("board", table.Board, (x, card) => x.Value("card", card));
            s.List("steps", table.Steps, PokerStep.Sync);
            return table;
        }

        /// <summary>False for a table that no game could have led to.</summary>
        internal bool IsSound(int regulars)
        {
            if (Seats.Count != Poker.Seats || Blind < 1 || Button < 0 || Button >= Seats.Count || Turn < 0 || Turn >= Seats.Count || Board.Count > 5 || Seats[0].Regular >= 0) return false;
            var used = new bool[Poker.Cards];
            bool IsNew(int card) => card >= 0 && card < Poker.Cards && !used[card] && (used[card] = true);
            foreach (int card in Board) if (!IsNew(card)) return false;
            for (int i = 0; i < Seats.Count; i++)
            {
                PokerSeat seat = Seats[i];
                if (i > 0 && (seat.Regular < 0 || seat.Regular >= regulars)) return false;
                if (seat.Stack < 0 || seat.Bet < 0 || seat.In < seat.Bet || seat.Cards.Count != 2) return false;
                foreach (int card in seat.Cards) if (!IsNew(card)) return false;
            }
            return true;
        }
    }
}
