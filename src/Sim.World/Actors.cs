using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    public enum Role
    {
        Player = 1,
        Ai = 2,
        Moderator = 3,
        Admin = 4,
        Owner = 5,
        CentralBank = 6,
    }

    /// <summary>Everyone who can act, and what they are allowed to do. IDs are positions, so they never change.</summary>
    public sealed class ActorRegistry
    {
        private readonly List<string> _names = new List<string>();
        private readonly List<Role> _roles = new List<Role>();
        private readonly List<long> _lastNumber = new List<long>();

        public int Count => _names.Count;

        internal ActorId Add(string name, Role role)
        {
            _names.Add(name);
            _roles.Add(role);
            _lastNumber.Add(0);
            return new ActorId(_names.Count - 1);
        }

        public bool Exists(ActorId id) => id.Value >= 0 && id.Value < _names.Count;
        public string NameOf(ActorId id) => _names[Index(id)];
        public Role RoleOf(ActorId id) => _roles[Index(id)];

        /// <summary>The highest command number accepted from this actor so far.</summary>
        public long LastNumber(ActorId id) => _lastNumber[Index(id)];

        internal void Rename(ActorId id, string name) => _names[Index(id)] = name;

        internal void SetRole(ActorId id, Role role) => _roles[Index(id)] = role;

        internal void SetLastNumber(ActorId id, long number) => _lastNumber[Index(id)] = number;

        private int Index(ActorId id)
        {
            if (!Exists(id)) throw new ArgumentOutOfRangeException(nameof(id), "No such actor.");
            return (int)id.Value;
        }

        public void Sync(StateSync s)
        {
            s.List("names", _names, (x, name) => x.Value("name", name));
            s.List("roles", _roles, (x, role) => (Role)x.Value("role", (int)role));
            s.List("last_numbers", _lastNumber, (x, number) => x.Value("number", number));
        }
    }
}
