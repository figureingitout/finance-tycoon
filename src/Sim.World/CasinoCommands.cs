using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;

namespace Tycoon.Sim.World
{
    /// <summary>Something a guest of a casino does.</summary>
    public abstract class CasinoCommand : Command
    {
    }

    /// <summary>Goes to a casino, or to one of the player's own.</summary>
    public sealed class VisitCasino : CasinoCommand
    {
        public VisitCasino(string place, int firm = 0)
        {
            Place = place;
            Firm = firm;
        }

        public string Place { get; private set; }

        /// <summary>The number of the player's own casino, or 0.</summary>
        public int Firm { get; private set; }
        public override string Kind => "visit_casino";

        public override void Sync(StateSync s)
        {
            Place = s.Value("place", Place);
            Firm = s.Value("firm", Firm);
        }
    }

    public sealed class LeaveCasino : CasinoCommand
    {
        public override string Kind => "leave_casino";
        public override void Sync(StateSync s) { }
    }

    /// <summary>Bets on a new hand of blackjack.</summary>
    public sealed class DealBlackjack : CasinoCommand
    {
        public DealBlackjack(Money stake) { Stake = stake; }
        public Money Stake { get; private set; }
        public override string Kind => "deal_blackjack";
        public override void Sync(StateSync s) => Stake = s.Value("stake", Stake);
    }

    public enum BlackjackMove
    {
        Hit = 1,
        Stand = 2,

        /// <summary>Twice the bet for exactly one more card.</summary>
        Double = 3,

        /// <summary>Two hands out of a pair, each with the full bet.</summary>
        Split = 4,
    }

    public sealed class PlayBlackjack : CasinoCommand
    {
        public PlayBlackjack(BlackjackMove move) { Move = move; }
        public BlackjackMove Move { get; private set; }
        public override string Kind => "play_blackjack";
        public override void Sync(StateSync s) => Move = (BlackjackMove)s.Value("move", (int)Move);
    }

    public sealed class SpinRoulette : CasinoCommand
    {
        public const int MostBets = 12;
        public SpinRoulette(params RouletteBet[] bets) { Bets.AddRange(bets); }
        public List<RouletteBet> Bets { get; } = new List<RouletteBet>();
        public override string Kind => "spin_roulette";
        public override void Sync(StateSync s) => s.List("bets", Bets, RouletteBet.Sync);
    }

    public sealed class PullSlots : CasinoCommand
    {
        public PullSlots(Money stake) { Stake = stake; }
        public Money Stake { get; private set; }
        public override string Kind => "pull_slots";
        public override void Sync(StateSync s) => Stake = s.Value("stake", Stake);
    }

    /// <summary>Sits down at a poker table, if the guest does not sit there already, and gets new cards.</summary>
    public sealed class DealHoldem : CasinoCommand
    {
        public DealHoldem(Money blind) { Blind = blind; }

        /// <summary>The big blind, which says how high the table plays.</summary>
        public Money Blind { get; private set; }
        public override string Kind => "deal_holdem";
        public override void Sync(StateSync s) => Blind = s.Value("blind", Blind);
    }

    public sealed class PlayHoldem : CasinoCommand
    {
        public PlayHoldem(PokerMove move, Money to = default)
        {
            Move = move;
            To = to;
        }

        public PokerMove Move { get; private set; }

        /// <summary>For a bet or a raise: what the guest then has in the pot since the last cards.</summary>
        public Money To { get; private set; }
        public override string Kind => "play_holdem";

        public override void Sync(StateSync s)
        {
            Move = (PokerMove)s.Value("move", (int)Move);
            To = s.Value("to", To);
        }
    }

    /// <summary>How high guests may bet at the tables of a casino that a player owns.</summary>
    public sealed class SetTableLimits : FirmCommand
    {
        public SetTableLimits(int firm, TableLimits limits) : base(firm) { Limits = limits; }
        public TableLimits Limits { get; private set; }
        public override string Kind => "set_table_limits";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Limits = (TableLimits)s.Value("limits", (int)Limits);
        }
    }
}
