using System;

namespace Tycoon.Sim.Core
{
    /// <summary>A stable number for anyone who can act: players, AI traders, companies, banks and the Central Bank.</summary>
    public readonly struct ActorId : IEquatable<ActorId>, IComparable<ActorId>
    {
        public readonly long Value;

        public ActorId(long value) { Value = value; }

        public bool Equals(ActorId other) => Value == other.Value;
        public override bool Equals(object? obj) => obj is ActorId other && Equals(other);
        public override int GetHashCode() => Value.GetHashCode();
        public int CompareTo(ActorId other) => Value.CompareTo(other.Value);
        public static bool operator ==(ActorId a, ActorId b) => a.Value == b.Value;
        public static bool operator !=(ActorId a, ActorId b) => a.Value != b.Value;
        public override string ToString() => "actor-" + Value;
    }
}
