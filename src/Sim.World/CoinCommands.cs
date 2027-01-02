using System;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    public enum CoinMove
    {
        /// <summary>From the broker into the player's own wallet, at once.</summary>
        ToWallet = 1,

        /// <summary>From the wallet back to the broker, which takes an hour.</summary>
        ToBroker = 2,

        /// <summary>Locks coins in the wallet up, so that they earn rewards.</summary>
        Lock = 3,

        /// <summary>Ends that. The coins earn nothing more and are free some days later.</summary>
        Unlock = 4,
    }

    /// <summary>Moves the player's coins between the broker and their own wallet, or locks them up there.</summary>
    public sealed class MoveCoins : Command
    {
        public MoveCoins(string coin, CoinMove move, long units)
        {
            Coin = coin;
            Move = move;
            Units = units;
        }

        public string Coin { get; private set; }
        public CoinMove Move { get; private set; }

        /// <summary>In units of the exchange, each some power of ten of coins.</summary>
        public long Units { get; private set; }
        public override string Kind => "move_coins";

        public override void Sync(StateSync s)
        {
            Coin = s.Value("coin", Coin);
            Move = (CoinMove)s.Value("move", (int)Move);
            Units = s.Value("units", Units);
        }
    }
}
