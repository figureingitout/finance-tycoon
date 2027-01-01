using System;

namespace Tycoon.Sim.Property
{
    /// <summary>The colors a house is painted in. Each is a place in the map's list, counted from 1, or 0 for the color it was built with.</summary>
    public readonly struct HomePaint : IEquatable<HomePaint>
    {
        private const int Step = 100;
        public readonly int Walls, Roof, Door;

        public HomePaint(int walls, int roof, int door)
        {
            if (walls < 0 || roof < 0 || door < 0 || walls >= Step || roof >= Step || door >= Step) throw new ArgumentOutOfRangeException(nameof(walls));
            Walls = walls;
            Roof = roof;
            Door = door;
        }

        /// <summary>All three as one number, for the save.</summary>
        public int Number => (Walls * Step + Roof) * Step + Door;

        public static HomePaint From(int number) => new HomePaint(number / (Step * Step), number / Step % Step, number % Step);

        public bool IsOriginal => Number == 0;
        public bool Equals(HomePaint other) => Number == other.Number;
        public override bool Equals(object? obj) => obj is HomePaint other && Equals(other);
        public override int GetHashCode() => Number;
    }
}
