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
                _cues.Enqueue(IsWon ? Cue.Winnings : after.Game == CasinoGame.Blackjack ? Cue.Card : Cue.ReelStop);
                return;
            }
            _plan.Clear();
            _passed = 0;
            IsRunning = true;
            Cards = null;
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
