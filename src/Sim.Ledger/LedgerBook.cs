using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Ledger
{
    public readonly struct AccountId : IEquatable<AccountId>
    {
        public readonly int Value;
        public AccountId(int value) { Value = value; }
        public bool Equals(AccountId other) => Value == other.Value;
        public override bool Equals(object? obj) => obj is AccountId other && Equals(other);
        public override int GetHashCode() => Value;
        public override string ToString() => "account-" + Value;
    }

    public enum AccountKind
    {
        Cash = 1,

        /// <summary>Where new money comes from. Its balance is negative by exactly the amount in circulation.</summary>
        Issuer = 2,
    }

    public readonly struct AccountView
    {
        public readonly AccountId Id;
        public readonly ActorId Owner;
        public readonly AccountKind Kind;
        public readonly Money Balance;

        public AccountView(AccountId id, ActorId owner, AccountKind kind, Money balance)
        {
            Id = id;
            Owner = owner;
            Kind = kind;
            Balance = balance;
        }
    }

    public enum TransferOutcome
    {
        Done = 0,
        AmountNotPositive = 1,
        SameAccount = 2,
        UnknownAccount = 3,
        NotEnoughMoney = 4,
        TooLarge = 5,
    }

    /// <summary>
    /// Every balance in the game. Money only ever moves from one account to another, so all balances always add
    /// up to zero. There is deliberately no method that sets a balance.
    /// </summary>
    public sealed class LedgerBook
    {
        private readonly List<ActorId> _owners = new List<ActorId>();
        private readonly List<AccountKind> _kinds = new List<AccountKind>();
        private readonly List<long> _balances = new List<long>();

        public int Count => _balances.Count;

        /// <summary>How many transfers have been made. Part of the state hash, so history differences show up.</summary>
        public long TransferCount { get; private set; }

        public AccountId Open(ActorId owner, AccountKind kind)
        {
            _owners.Add(owner);
            _kinds.Add(kind);
            _balances.Add(0);
            return new AccountId(_balances.Count - 1);
        }

        public bool Exists(AccountId id) => id.Value >= 0 && id.Value < _balances.Count;

        public AccountView Get(AccountId id)
        {
            if (!Exists(id)) throw new ArgumentOutOfRangeException(nameof(id), "No such account.");
            return new AccountView(id, _owners[id.Value], _kinds[id.Value], Money.FromCents(_balances[id.Value]));
        }

        /// <summary>Moves money, or changes nothing and says why.</summary>
        public TransferOutcome Transfer(AccountId from, AccountId to, Money amount)
        {
            if (amount.Cents <= 0) return TransferOutcome.AmountNotPositive;
            if (!Exists(from) || !Exists(to)) return TransferOutcome.UnknownAccount;
            if (from.Equals(to)) return TransferOutcome.SameAccount;

            long source = _balances[from.Value];
            long target = _balances[to.Value];
            if (_kinds[from.Value] != AccountKind.Issuer && source < amount.Cents) return TransferOutcome.NotEnoughMoney;
            if (source < long.MinValue + 1 + amount.Cents || target > long.MaxValue - amount.Cents) return TransferOutcome.TooLarge;

            _balances[from.Value] = source - amount.Cents;
            _balances[to.Value] = target + amount.Cents;
            TransferCount++;
            return TransferOutcome.Done;
        }

        /// <summary>Always zero. Checked by tests and once a game day in debug builds.</summary>
        public Money Sum()
        {
            decimal total = 0;
            foreach (long balance in _balances) total += balance;
            return Money.FromCents((long)total);
        }

        public void WriteTo(StateHasher hash)
        {
            hash.Write((long)_balances.Count);
            for (int i = 0; i < _balances.Count; i++)
            {
                hash.Write(_owners[i].Value);
                hash.Write((long)_kinds[i]);
                hash.Write(_balances[i]);
            }
            hash.Write(TransferCount);
        }
    }
}
