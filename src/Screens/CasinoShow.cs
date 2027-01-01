using System;
using System.Collections.Generic;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>One card on the table, and when it moves. Times are in seconds from the tap.</summary>
    internal sealed class DealtCard
    {
        /// <summary>When a card moves that was there before.</summary>
        public const float Always = -10, Never = 1_000_000;
        public const float Flies = 0.3f, Flips = 0.18f;

        /// <summary>Below zero if nobody may know it yet.</summary>
        public int Card;
        public float At = Always, Turns = Always;

        /// <summary>How far it is on its way from the shoe, from 0 to 1.</summary>
        public float Way(float now) => Math.Max(0, Math.Min(1, (now - At) / Flies));

        /// <summary>How far it is turned over, from 0 to 1.</summary>
        public float Turned(float now) => Math.Max(0, Math.Min(1, (now - Turns) / Flips));
        public bool IsThere(float now) => now >= At;
        public bool IsRead(float now) => Card >= 0 && now >= Turns + Flips;
    }

    /// <summary>The cards on the table, and the order in which they come.</summary>
    internal sealed class Deal
    {
        private const float Between = 0.42f, BeforeTheDealer = 0.25f;

        public readonly List<List<DealtCard>> Hands = new List<List<DealtCard>>();
        public readonly List<DealtCard> Dealer = new List<DealtCard>();

        /// <summary>When the last card lies.</summary>
        public float Ends { get; private set; }

        /// <summary>When each card leaves the shoe, or is turned over.</summary>
        public readonly List<float> Sounds = new List<float>();

        /// <summary>Everything as it lies now.</summary>
        public static Deal Still(CasinosView view)
        {
            var deal = new Deal();
            foreach (CardHandView hand in view.Hands) deal.Hands.Add(hand.Cards.ConvertAll(card => new DealtCard { Card = card }));
            deal.Dealer.AddRange(view.Dealer.Cards.ConvertAll(card => new DealtCard { Card = card }));
            if (view.IsPlaying) deal.Dealer.Add(new DealtCard { Card = -1, Turns = DealtCard.Never });
            return deal;
        }

        /// <summary>What was on the table stays, and what is new comes one card after the other. Whatever is new to the dealer comes last.</summary>
        public static Deal Of(CasinosView before, CasinosView after)
        {
            Deal deal = Still(after);
            float now = 0;
            void Bring(DealtCard card, bool isOpen = true)
            {
                deal.Sounds.Add(now);
                card.At = now;
                card.Turns = isOpen ? now + DealtCard.Flies : DealtCard.Never;
                now += Between;
            }
            const int hidden = 1;
            if (!before.IsPlaying)
            {
                Bring(deal.Hands[0][0]);
                Bring(deal.Dealer[0]);
                Bring(deal.Hands[0][1]);
                Bring(deal.Dealer[1], false);
            }
            for (int i = 0; i < deal.Hands.Count; i++)
            {
                // A pair that was split leaves one card in each hand.
                int kept = !before.IsPlaying ? 2 : after.Hands.Count > before.Hands.Count ? 1 : before.Hands[i].Cards.Count;
                for (int k = kept; k < deal.Hands[i].Count; k++) Bring(deal.Hands[i][k]);
            }
            if (!after.IsPlaying)
            {
                if (now > 0) now += BeforeTheDealer;
                deal.Dealer[hidden].Turns = now;
                deal.Sounds.Add(now);
                now += Between;
                for (int k = hidden + 1; k < deal.Dealer.Count; k++) Bring(deal.Dealer[k]);
            }
            foreach (List<DealtCard> hand in deal.Hands) deal.Note(hand);
            deal.Note(deal.Dealer);
            return deal;
        }

        private void Note(List<DealtCard> cards)
        {
            foreach (DealtCard card in cards) Ends = Math.Max(Ends, Math.Max(card.At + DealtCard.Flies, card.Turns < DealtCard.Never ? card.Turns + DealtCard.Flips : 0));
        }
    }

    /// <summary>What can be seen at a poker table at one moment.</summary>
    internal sealed class PokerMoment
    {
        public readonly Money[] Stacks, Bets;
        public readonly bool[] Folded;

        /// <summary>The last thing each of them did since the last cards came, or empty.</summary>
        public readonly string[] Words;
        public Money Pot;

        /// <summary>Cards on the table, how far the newest have come from 0 to 1, and how far the first two cards have.</summary>
        public int Board;
        public float NewCards = 1, OwnCards = 1;
        public int OldBoard;
        public bool IsShown, IsPaid;

        /// <summary>Who does something right now, or -1.</summary>
        public int Now = -1;
        public PokerMoment(int seats) => (Stacks, Bets, Folded, Words) = (new Money[seats], new Money[seats], new bool[seats], new string[seats]);
    }

    /// <summary>Plays back what happened at the poker table since the player's last tap, one person after the other.</summary>
    internal sealed class PokerShow
    {
        private readonly PokerView _after;
        private readonly List<float> _at = new List<float>();
        public readonly List<(float At, Cue Cue)> Sounds = new List<(float, Cue)>();
        public float Ends { get; private set; }

        public PokerShow(PokerView after)
        {
            _after = after;
            float now = 0;
            bool isOut = false;
            foreach (PokerStepView step in after.Steps)
            {
                _at.Add(now);
                isOut |= step.Kind == PokerStepKind.Fold && step.Who == 0;
                Cue cue = Sound(step.Kind);
                if (cue != Cue.None) Sounds.Add((now, cue));

                // Nobody wants to wait long for a hand they are not in.
                now += Lasts(step) * (isOut ? 0.45f : 1);
            }
            Ends = now;
        }

        private static Cue Sound(PokerStepKind kind)
        {
            switch (kind)
            {
                case PokerStepKind.Deal:
                case PokerStepKind.Street:
                case PokerStepKind.Show: return Cue.Card;
                case PokerStepKind.Call:
                case PokerStepKind.Bet:
                case PokerStepKind.Raise: return Cue.ReelStop;
                default: return Cue.None;
            }
        }

        private static float Lasts(PokerStepView step)
        {
            switch (step.Kind)
            {
                case PokerStepKind.Blind: return 0.2f;
                case PokerStepKind.Deal: return 0.7f;
                case PokerStepKind.Fold: return step.Who == 0 ? 0.1f : 0.45f;
                case PokerStepKind.Check: return step.Who == 0 ? 0.1f : 0.5f;
                case PokerStepKind.Call: return step.Who == 0 ? 0.25f : 0.6f;
                case PokerStepKind.Bet:
                case PokerStepKind.Raise: return step.Who == 0 ? 0.3f : 0.9f;
                case PokerStepKind.Street: return 0.9f;
                case PokerStepKind.Show: return 1.2f;
                default: return 0.5f;
            }
        }

        /// <summary>What somebody did, in a word or two.</summary>
        public static string WordsOf(PokerStepView step)
        {
            switch (step.Kind)
            {
                case PokerStepKind.Fold: return "Folds";
                case PokerStepKind.Check: return "Checks";
                case PokerStepKind.Blind: return "Blind";
                case PokerStepKind.Call: return step.AllIn ? "All in" : "Calls";
                case PokerStepKind.Bet: return step.AllIn ? "All in" : "Bets";
                case PokerStepKind.Raise: return step.AllIn ? "All in" : "Raises";
                default: return "";
            }
        }

        /// <summary>The table as it lies now, after everything.</summary>
        public static PokerMoment Still(PokerView view) => At(view, null, 0);
        public PokerMoment At(float seconds) => At(_after, _at, seconds);

        private static PokerMoment At(PokerView view, List<float>? times, float seconds)
        {
            // Going back from how it ended gives how it began.
            var table = new PokerMoment(view.Seats.Count) { Pot = view.Pot, Board = view.Board.Count };
            bool isNew = view.Steps.Exists(step => step.Kind == PokerStepKind.Deal);
            for (int i = 0; i < view.Seats.Count; i++)
            {
                PokerSeatView seat = view.Seats[i];
                table.Stacks[i] = seat.Stack;
                table.Folded[i] = seat.Folded;
                table.Words[i] = seat.Folded ? "Folded" : "";
            }
            var since = new Money[view.Seats.Count];
            foreach (PokerStepView step in view.Steps)
            {
                if (step.Kind == PokerStepKind.Street)
                {
                    table.Board = Math.Min(table.Board, step.Who == 3 ? 0 : step.Who - 1);
                    for (int i = 0; i < since.Length; i++) since[i] = Money.Zero;
                }
                else if (step.Kind == PokerStepKind.Win) table.Stacks[step.Who] -= step.Amount;
                else if (step.Kind == PokerStepKind.Fold) (table.Folded[step.Who], table.Words[step.Who]) = (false, "");
                else if (step.Amount > Money.Zero)
                {
                    table.Stacks[step.Who] += step.Amount;
                    table.Pot -= step.Amount;
                }
            }

            // What lay in front of them before the first step: the same as at the end, less what came since, if no cards came in between.
            bool sameStreet = !view.Steps.Exists(step => step.Kind == PokerStepKind.Street);
            if (!isNew)
            {
                Money high = Money.Zero;
                for (int i = 0; i < view.Seats.Count; i++)
                {
                    Money own = sameStreet ? view.Seats[i].Bet : Money.Zero;
                    foreach (PokerStepView step in view.Steps) if (sameStreet && step.Who == i && (step.Kind == PokerStepKind.Call || step.Kind == PokerStepKind.Bet || step.Kind == PokerStepKind.Raise)) own -= step.Amount;
                    table.Bets[i] = own;
                    high = Money.Max(high, own);
                }
            }
            else table.OwnCards = 0;
            table.OldBoard = table.Board;
            for (int i = 0; i < view.Steps.Count; i++)
            {
                if (times != null && times[i] > seconds) break;
                PokerStepView step = view.Steps[i];
                float since0 = times == null ? 10 : seconds - times[i];
                bool isLast = times != null && (i + 1 == times.Count || times[i + 1] > seconds);
                table.Now = -1;
                switch (step.Kind)
                {
                    case PokerStepKind.Deal:
                        table.OwnCards = Math.Min(1, since0 / 0.5f);
                        break;
                    case PokerStepKind.Street:
                        table.OldBoard = table.Board;
                        table.Board = step.Who;
                        table.NewCards = Math.Min(1, since0 / 0.4f);
                        for (int k = 0; k < view.Seats.Count; k++)
                        {
                            table.Bets[k] = Money.Zero;
                            if (!table.Folded[k]) table.Words[k] = table.Stacks[k] == Money.Zero ? "All in" : "";
                        }
                        break;
                    case PokerStepKind.Show:
                        table.IsShown = true;
                        break;
                    case PokerStepKind.Win:
                        table.Stacks[step.Who] += step.Amount;
                        table.Words[step.Who] = "Gets";
                        table.Bets[step.Who] = step.Amount;
                        table.IsPaid = true;
                        break;
                    case PokerStepKind.Fold:
                        table.Folded[step.Who] = true;
                        table.Words[step.Who] = "Folds";
                        if (isLast) table.Now = step.Who;
                        break;
                    default:
                        table.Stacks[step.Who] -= step.Amount;
                        table.Bets[step.Who] += step.Amount;
                        table.Pot += step.Amount;
                        table.Words[step.Who] = WordsOf(step);
                        if (isLast && step.Kind != PokerStepKind.Blind) table.Now = step.Who;
                        break;
                }
            }
            if (table.IsPaid) for (int i = 0; i < view.Seats.Count; i++) if (table.Words[i] != "Gets") table.Bets[i] = Money.Zero;
            return table;
        }
    }

    /// <summary>
    /// The movement at a casino table: cards come one by one, the wheel spins, the reels roll. The game has already
    /// decided everything. This only keeps what is said about it back until it can be seen.
    /// </summary>
    internal sealed class CasinoShow
    {
        /// <summary>In seconds: how long the wheel turns, and when the ball starts to fall and lies still in it.</summary>
        public const float WheelTurns = 5.2f, BallFalls = 3.2f, BallLies = 4.2f;

        /// <summary>In seconds: when each reel stops.</summary>
        public static readonly float[] ReelStops = { 1.1f, 1.7f, 2.4f };

        /// <summary>How long the end can be seen before the page says it, in seconds.</summary>
        private const float Rest = 0.25f;

        private readonly List<(float At, Cue Cue)> _plan = new List<(float, Cue)>();
        private readonly Queue<Cue> _cues = new Queue<Cue>();
        private long _passed;
        private float _ends;

        /// <summary>False where nothing may move. A round is then over at once.</summary>
        public bool Moves;
        public bool IsRunning { get; private set; }

        /// <summary>What was on the table before the tap, and after it.</summary>
        public CasinosView Before { get; private set; } = new CasinosView();
        public CasinosView After { get; private set; } = new CasinosView();
        public Deal? Cards { get; private set; }
        public PokerShow? Poker { get; private set; }
        public float Seconds => _passed / 1000f;

        /// <summary>What was won, as long as nobody may know. It is already in the bank.</summary>
        public Money Hidden => IsRunning && !After.IsPlaying ? After.Paid : Money.Zero;

        public void Start(CasinosView before, CasinosView after)
        {
            End();
            Before = before;
            After = after;
            if (!Moves)
            {
                _cues.Enqueue(IsWon ? Cue.Winnings : after.Game == CasinoGame.Blackjack || after.Game == CasinoGame.Holdem ? Cue.Card : Cue.ReelStop);
                return;
            }
            _plan.Clear();
            _passed = 0;
            IsRunning = true;
            Cards = null;
            Poker = null;
            switch (after.Game)
            {
                case CasinoGame.Blackjack:
                    Cards = Deal.Of(before, after);
                    foreach (float at in Cards.Sounds) _plan.Add((at, Cue.Card));
                    _ends = Cards.Ends;
                    break;
                case CasinoGame.Roulette:
                    _plan.Add((0, Cue.Wheel));
                    _ends = WheelTurns;
                    break;
                case CasinoGame.Holdem:
                    Poker = new PokerShow(after.Poker!);
                    foreach ((float at, Cue cue) in Poker.Sounds) _plan.Add((at, cue));
                    _ends = Poker.Ends;
                    break;
                default:
                    _plan.Add((0, Cue.Reels));
                    foreach (float stop in ReelStops) _plan.Add((stop, Cue.ReelStop));
                    _ends = ReelStops[ReelStops.Length - 1];
                    break;
            }
            _ends += Rest;
            Pass(0);
        }

        private bool IsWon => !After.IsPlaying && After.Won > Money.Zero;

        /// <summary>Call with the time that passes.</summary>
        /// <returns>True if it has just ended, so that the page can say how.</returns>
        public bool Pass(int milliseconds)
        {
            if (!IsRunning) return false;
            _passed += milliseconds;
            while (_plan.Count > 0 && _plan[0].At <= Seconds)
            {
                _cues.Enqueue(_plan[0].Cue);
                _plan.RemoveAt(0);
            }
            if (Seconds < _ends) return false;
            IsRunning = false;
            if (IsWon) _cues.Enqueue(Cue.Winnings);
            return true;
        }

        /// <summary>For a player who does not want to wait.</summary>
        public void Skip()
        {
            if (!IsRunning) return;
            End();
            if (IsWon) _cues.Enqueue(Cue.Winnings);
        }

        /// <summary>Stops without a word, because the player looks at something else.</summary>
        public void End()
        {
            if (!IsRunning) return;
            IsRunning = false;
            _plan.Clear();
            _cues.Clear();
            _cues.Enqueue(Cue.Hush);
        }

        /// <summary>The next sound to play now, or none.</summary>
        public Cue TakeCue() => _cues.Count > 0 ? _cues.Dequeue() : Cue.None;
    }
}
